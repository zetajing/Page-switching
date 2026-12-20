using System.ComponentModel;
using System.Data;
using System.Text;
using System.Text.Json;

namespace Page_switching.panel;

public partial class Data : UserControl
{
    private const int DEFAULT_HISTORY_DAYS = 30;
    private const int TABLE_SAMPLE_LIMIT = 2000;

    private readonly DataTable sessionGridRows = new();
    private readonly DataTable sampleGridRows = new();
    private WaveDataWorkspace? _workspace;
    private readonly Dictionary<DataRow, WaveCaptureManifest> _sessionManifests = new();
    internal event Action<WaveCaptureManifest, int?>? AnalysisRequested;
    internal event EventHandler? DatabaseRequested;

    private void DatabaseButton_Click(object? sender, EventArgs e) => DatabaseRequested?.Invoke(this, e);

    public Data()
    {
        InitializeComponent();
        InitializeTables();
        if (LicenseManager.UsageMode == LicenseUsageMode.Designtime) return;
        _workspace = WaveDataWorkspace.Shared;
        fromDate.Value = DateTime.Today.AddDays(-DEFAULT_HISTORY_DAYS);
        toDate.Value = DateTime.Today;
        channelPicker.Items.Add("全部");
        for (var channel = 1; channel <= 6; channel++) channelPicker.Items.Add($"CH{channel}");
        channelPicker.SelectedIndex = 0;
        refreshButton.Click += (_, _) => RefreshSessions();
        channelPicker.SelectedIndexChanged += (_, _) => RefreshSessions();
        sessionGrid.SelectIndexChanged += (_, _) => ShowSelectedSession();
        importButton.Click += (_, _) => ImportLegacy();
        exportButton.Click += (_, _) => ExportSelected();
        syncButton.Click += async (_, _) => await SyncAsync();
        legacyExportButton.Click += async (_, _) => await ExportLegacyAsync();
        analyzeButton.Click += (_, _) => OpenSelectedAnalysis();
        VisibleChanged += Data_VisibleChanged;
        RefreshSessions();
    }

    // 页面显示时再刷新列表，隐藏页面保持原有会话选择和采样内容。
    private void Data_VisibleChanged(object? sender, EventArgs e)
    {
        if (Visible)
        {
            RefreshSessions();
        }
    }

    private void InitializeTables()
    {
        TableColumns.Initialize(sessionGrid, sessionGridRows, false,
            "任务 ID", "开始时间", "通道", "样本数", "数据库");

        TableColumns.Initialize(sampleGrid, sampleGridRows, false,
            "采样时间", "通道", "原始计数", "标定值 (mm)");
    }

    // 先刷新采集文件，再请求主窗体切页；失败时保留当前页面和错误提示。
    private void OpenSelectedAnalysis()
    {
        var manifest = SelectedManifest();
        if (manifest is null)
        {
            status.Text = "请先选择采集任务。";
            return;
        }

        try
        {
            _workspace!.FlushActiveSession();
            AnalysisRequested?.Invoke(manifest, SelectedChannel());
        }
        catch (Exception ex)
        {
            status.Text = "打开分析失败：" + ex.Message;
        }
    }

    private void RefreshSessions()
    {
        if (_workspace is null) return;
        // 表格刷新会重建所有行。记住完整任务编号，不能用界面显示的前八位恢复选择。
        Guid? selected_id = SelectedManifest()?.SessionId;
        DataRow? selected_row = null;
        sessionGridRows.Rows.Clear();
        _sessionManifests.Clear();
        sampleGridRows.Rows.Clear();
        preview.ClearSamples();

        DateTime first_day = (fromDate.Value ?? DateTime.Today).Date;
        DateTime last_day = (toDate.Value ?? DateTime.Today).Date;
        int? channel = SelectedChannel();
        foreach (var manifest in _workspace.ListSessions())
        {
            DateTime started_at = manifest.StartedAt.LocalDateTime;
            if (started_at.Date < first_day || started_at.Date > last_day)
            {
                continue;
            }

            if (channel.HasValue && !manifest.Channels.Contains(channel.Value))
            {
                continue;
            }

            string short_id = manifest.SessionId.ToString("N")[..8];
            string channels = string.Join(", ", manifest.Channels.Select(number => $"CH{number}"));
            DataRow row = sessionGridRows.Rows.Add(short_id, started_at.ToString("yyyy-MM-dd HH:mm:ss"),
                channels, manifest.SampleCount.ToString("N0"), manifest.SyncStatus);
            _sessionManifests[row] = manifest;
            if (selected_row is null && manifest.SessionId == selected_id)
            {
                selected_row = row;
            }
        }

        // AntdUI 不自动监听 DataTable 增删。原任务被筛掉时选中第一行。
        sessionGrid.Refresh();
        sampleGrid.Refresh();
        status.Text = $"找到 {sessionGridRows.Rows.Count} 个采集任务。";
        if (sessionGridRows.Rows.Count > 0)
        {
            selected_row ??= sessionGridRows.Rows[0];
            sessionGrid.SetSelected(selected_row, true);
        }
        ShowSelectedSession();
    }

    private WaveCaptureManifest? SelectedManifest()
    {
        var row = sessionGrid.SelectedsReal().OfType<DataRow>().FirstOrDefault();
        return row is not null && _sessionManifests.TryGetValue(row, out var manifest) ? manifest : null;
    }

    // 第 0 项为“全部”，其余下标恰好就是通道号。
    private int? SelectedChannel() => channelPicker.SelectedIndex > 0 ? channelPicker.SelectedIndex : null;

    private void ShowSelectedSession()
    {
        if (_workspace is null) return;
        sampleGridRows.Rows.Clear();
        preview.ClearSamples();
        var manifest = SelectedManifest();
        if (manifest is null)
        {
            sampleGrid.Refresh();
            return;
        }

        try
        {
            // 表格从文件开头读取；曲线另外读取单个通道最近的样本。
            int? channel = SelectedChannel();
            var samples = _workspace.ReadSamples(manifest, channel, TABLE_SAMPLE_LIMIT);
            foreach (var sample in samples)
            {
                string timestamp = sample.Timestamp.LocalDateTime.ToString("HH:mm:ss.fff");
                string raw_count = sample.RawCount?.ToString() ?? "—";
                string water_level = sample.CalibratedValue?.ToString("0.####") ?? "未标定";
                sampleGridRows.Rows.Add(timestamp, $"CH{sample.Channel}", raw_count, water_level);
            }
            sampleGrid.Refresh();
            ShowRecentSamples(_workspace, manifest, SelectedChannel());
            status.Text = BuildSessionStatus(manifest);
        }
        catch (Exception ex)
        {
            status.Text = "读取采集记录失败：" + ex.Message;
        }
    }

    private void ShowRecentSamples(WaveDataWorkspace workspace, WaveCaptureManifest manifest, int? channel)
    {
        // 选择“全部”时，沿用任务中的第一个通道，避免把不同通道连成一条曲线。
        int preview_channel = channel ?? manifest.Channels.FirstOrDefault();
        var recent = workspace.ReadRecentSamples(manifest, preview_channel > 0 ? preview_channel : null);
        var chart = new List<double>(recent.Count);
        bool has_calibration = false;
        foreach (var sample in recent)
        {
            if (sample.CalibratedValue.HasValue)
            {
                chart.Add(sample.CalibratedValue.Value);
                has_calibration = true;
            }
            else
            {
                // 沿用原预览规则：两项都缺失时绘制 0，不修改原文件。
                chart.Add(sample.RawCount ?? 0);
            }
        }

        double interval_seconds = manifest.SampleRateHz > 0 ? 1.0 / manifest.SampleRateHz : 1;
        preview.UnitText = has_calibration ? "mm" : "count";
        preview.SetSamples(chart, interval_seconds);
    }

    private void ImportLegacy()
    {
        if (_workspace is null) return;
        using var dialog = new OpenFileDialog
        {
            Filter = "旧波浪采集文件 (*.txt;*.dat;*.csv)|*.txt;*.dat;*.csv|所有文件 (*.*)|*.*"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var manifest = _workspace.ImportLegacyCapture(dialog.FileName);
            fromDate.Value = manifest.StartedAt.LocalDateTime.Date;
            toDate.Value = manifest.StartedAt.LocalDateTime.Date;
            RefreshSessions();
            status.Text = "旧采集文件已导入；旧文件没有原始计数和真实采样时间，所显示时间按文件间隔推算。";
        }
        catch (Exception ex) { status.Text = "导入失败：" + ex.Message; }
    }

    private void ExportSelected()
    {
        var manifest = SelectedManifest();
        if (manifest is null) { status.Text = "请先选择采集任务。"; return; }
        using var dialog = new SaveFileDialog
        {
            Filter = "CSV 文件 (*.csv)|*.csv",
            DefaultExt = "csv",
            AddExtension = true,
            FileName = $"WaveHeight_{manifest.StartedAt:yyyyMMdd_HHmmss}.csv"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            // 按通道导出会新建文件，必须先阻止覆盖原始采集文件。
            string source_path = Path.GetFullPath(manifest.CsvPath);
            string export_path = Path.GetFullPath(dialog.FileName);
            if (string.Equals(source_path, export_path, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("导出位置不能是原始采集文件，请选择其他文件名。");
            }

            _workspace?.FlushActiveSession();
            int? channel = SelectedChannel();
            if (channel.HasValue)
            {
                ExportChannelCsv(manifest.CsvPath, dialog.FileName, channel.Value);
            }
            else
            {
                File.Copy(manifest.CsvPath, dialog.FileName, true);
            }

            // 附带原任务信息，即使只导出一个通道也保留原始任务编号及通道列表。
            var options = new JsonSerializerOptions { WriteIndented = true };
            string json = JsonSerializer.Serialize(manifest, options);
            File.WriteAllText(dialog.FileName + ".session.json", json);
            status.Text = "已导出：" + dialog.FileName + "；会话信息已保存在同名.session.json。";
        }
        catch (Exception ex) { status.Text = "导出失败：" + ex.Message; }
    }

    private static void ExportChannelCsv(string source_path, string export_path, int channel)
    {
        // 逐行筛选原文件，导出范围不受表格显示上限影响。
        string channel_text = channel.ToString();
        using var writer = new StreamWriter(export_path, false, new UTF8Encoding(true));
        writer.WriteLine("Timestamp,Channel,RawCount,CalibratedValue,CalibrationVersion");
        foreach (string line in File.ReadLines(source_path).Skip(1))
        {
            string[] fields = line.Split(',');
            if (fields.Length >= 2 && fields[1] == channel_text)
            {
                writer.WriteLine(line);
            }
        }
    }

    private async Task SyncAsync()
    {
        if (_workspace is null)
        {
            return;
        }

        SetSyncButtonEnabled(false);
        try
        {
            await _workspace.SynchronizeSessionsAsync();
            if (IsDisposed)
            {
                return;
            }

            RefreshSessions();
            status.Text = DatabaseSyncService.Shared.Status;
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                status.Text = "数据库同步失败，本地文件已保留：" + ex.Message;
            }
        }
        finally
        {
            if (!IsDisposed)
            {
                SetSyncButtonEnabled(true);
            }
        }
    }

    private static string BuildSessionStatus(WaveCaptureManifest manifest)
    {
        string message = $"任务 {manifest.SessionId:N}：{manifest.SampleCount:N0} 点；"
            + $"表格显示前 {TABLE_SAMPLE_LIMIT:N0} 点。文件：{manifest.CsvPath}";
        if (!string.IsNullOrWhiteSpace(manifest.SyncError))
        {
            message += "；数据库：" + manifest.SyncError;
        }

        return message;
    }

    private void SetSyncButtonEnabled(bool is_enabled)
    {
        syncButton.Enabled = is_enabled;
    }

    private async Task ExportLegacyAsync()
    {
        var manifest = SelectedManifest();
        if (_workspace is null || manifest is null) { status.Text = "请先选择采集任务。"; return; }
        if (_workspace.ActiveSession?.SessionId == manifest.SessionId)
        { status.Text = "请先结束采集再导出旧格式，以保持各通道样本数量一致。"; return; }
        using var dialog = new SaveFileDialog { Filter = "旧采集文件 (*.txt)|*.txt", DefaultExt = "txt", AddExtension = true };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var channel = SelectedChannel();
        legacyExportButton.Enabled = false;
        try
        {
            await Task.Run(() => _workspace.ExportLegacyCapture(manifest, dialog.FileName, channel));
            if (!IsDisposed) status.Text = "已导出旧格式：" + dialog.FileName + "；标定值单位保持不变，未转换单位。";
            OperationJournal.Record("数据管理", "旧格式导出：" + dialog.FileName);
        }
        catch (Exception ex)
        {
            if (!IsDisposed) status.Text = "旧格式导出失败：" + ex.Message;
            OperationJournal.Record("数据管理", ex.Message);
        }
        finally
        {
            if (!IsDisposed) legacyExportButton.Enabled = true;
        }
    }
}
