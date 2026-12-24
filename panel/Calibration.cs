using System.ComponentModel;
using System.Data;
using System.Globalization;

namespace Page_switching.panel;

public partial class Calibration : UserControl
{
    private readonly DataTable pointsGridRows = new();
    private WaveDataWorkspace? _workspace;
    private WaveCalibrationProfile? _profile;

    public Calibration()
    {
        InitializeComponent();
        InitializeTables();
        if (LicenseManager.UsageMode == LicenseUsageMode.Designtime) return;

        _workspace = WaveDataWorkspace.Shared;
        for (var channel = 1; channel <= 6; channel++)
            channelPicker.Items.Add($"CH{channel}");
        channelPicker.SelectedIndexChanged += (_, _) => LoadChannel();
        _workspace.SampleRecorded += Workspace_SampleRecorded;
        Disposed += Calibration_Disposed;
        channelPicker.SelectedIndex = 0;
    }

    private void FitButton_Click(object? sender, EventArgs e) =>
        Fit();

    private void BatchButton_Click(object? sender, EventArgs e) =>
        BatchCalibrationRequested?.Invoke(this, EventArgs.Empty);

    // 页面只发出切换请求，具体显示由主窗体处理。
    internal event EventHandler? BatchCalibrationRequested;

    private void InitializeTables()
    {
        TableColumns.Initialize(pointsGrid, pointsGridRows, true,
            "原始计数", "标定水位 (mm)");
        pointsGrid.EditMode = AntdUI.TEditMode.DoubleClick;
        pointsGrid.MultipleRows = true;
    }

    // 批量标定保存成功后，主窗体同步刷新这里的通道系数。
    internal void LoadChannel()
    {
        if (_workspace is null || channelPicker.SelectedIndex < 0) return;
        // 这里没有“全部”选项，下标 0 对应 CH1。工作区返回副本，编辑时不影响已保存的标定。
        int channel = channelPicker.SelectedIndex + 1;
        _profile = _workspace.GetCalibration(channel);
        pointsGridRows.Rows.Clear();
        foreach (var point in _profile.Points)
        {
            string raw_count = point.RawCount.ToString("R", CultureInfo.InvariantCulture);
            string level_mm = point.WaterLevel.ToString("R", CultureInfo.InvariantCulture);
            pointsGridRows.Rows.Add(raw_count, level_mm);
        }
        pointsGrid.Refresh();

        int? latest_raw = _workspace.GetLatestRaw(channel);
        rawValue.Text = latest_raw?.ToString(CultureInfo.CurrentCulture) ?? "--";
        result.Text = $"CH{channel}：零点 {_profile.ZeroRawCount:0.###}，斜率 {_profile.Slope:0.######}"
            + $"，截距 {_profile.Intercept:0.######}；版本 {_profile.Version[..8]}";
        if (channel > 1)
        {
            result.Text += "。设备协议待验证，暂不能读取实时值。";
        }
        if (_workspace.CalibrationLoadError is { } error)
        {
            result.Text += "；" + error;
        }
    }

    private void Workspace_SampleRecorded(object? sender, WaveSample sample)
    {
        // 先切回界面线程，再读取控件；关闭或尚未创建句柄时忽略刷新。
        if (IsDisposed || Disposing || !IsHandleCreated) return;
        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(() => Workspace_SampleRecorded(sender, sample));
            }
            catch (InvalidOperationException ex)
            {
                // 检查句柄后，窗体仍可能在回调排队前关闭。
                System.Diagnostics.Debug.WriteLine("标定页刷新原始计数失败：" + ex.Message);
            }
            return;
        }
        // 回调排队期间可能已切换通道，按当前选项再次核对。
        int selected_channel = channelPicker.SelectedIndex + 1;
        if (selected_channel != sample.Channel) return;
        rawValue.Text = sample.RawCount?.ToString(CultureInfo.CurrentCulture) ?? "--";
    }

    private void AddButton_Click(object? sender, EventArgs e)
    {
        if (_workspace is null || channelPicker.SelectedIndex < 0) return;
        int channel = channelPicker.SelectedIndex + 1;
        int? raw = _workspace.GetLatestRaw(channel);
        pointsGridRows.Rows.Add(raw?.ToString(CultureInfo.InvariantCulture) ?? "", "");
        pointsGrid.Refresh();
        result.Text = raw.HasValue ? "已加入当前原始值，请填写对应标定水位。" : "设备没有实时值，请手动填写原始计数和标定水位。";
    }

    private void RemoveButton_Click(object? sender, EventArgs e)
    {
        var selected_rows = pointsGrid.SelectedsReal().OfType<DataRow>().ToArray();
        foreach (DataRow row in selected_rows)
        {
            pointsGridRows.Rows.Remove(row);
        }
        pointsGrid.Refresh();
    }

    private void ZeroButton_Click(object? sender, EventArgs e)
    {
        if (_workspace is null || _profile is null) return;
        var raw = _workspace.GetLatestRaw(_profile.Channel);
        if (!raw.HasValue)
        {
            result.Text = "当前通道没有实时原始值，无法定零。";
            return;
        }
        _profile.ZeroRawCount = raw.Value;
        result.Text = $"CH{_profile.Channel} 零点设为 {raw.Value}。请重新计算并保存标定系数。";
    }

    private bool Fit()
    {
        if (_profile is null) return false;
        try
        {
            // 先提交正在编辑的单元格，再按表格顺序读取计数和毫米水位。
            pointsGrid.EditModeClose();
            var points = new List<WaveCalibrationPoint>();
            for (int i = 0; i < pointsGridRows.Rows.Count; i++)
            {
                DataRow row = pointsGridRows.Rows[i];
                string raw_text = Convert.ToString(row[0])?.Trim() ?? "";
                string level_text = Convert.ToString(row[1])?.Trim() ?? "";

                bool is_raw_valid = TryNumber(raw_text, out double raw_count) && double.IsFinite(raw_count);
                bool is_level_valid = TryNumber(level_text, out double level_mm) && double.IsFinite(level_mm);
                if (!is_raw_valid || !is_level_valid)
                {
                    throw new InvalidOperationException($"第 {i + 1} 行需要有效的原始计数和水位。");
                }

                points.Add(new WaveCalibrationPoint(raw_count, level_mm));
            }

            // 这里仅计算当前副本的系数，点击保存后才写入工作区。
            _profile.Points = points;
            _profile.Fit();
            result.Text = $"CH{_profile.Channel}：水位 = (原始值 - {_profile.ZeroRawCount:0.###})"
                + $" × {_profile.Slope:0.######} + {_profile.Intercept:0.######} mm";
            result.ForeColor = UiPalette.Success;
            return true;
        }
        catch (Exception ex)
        {
            result.Text = "计算失败：" + ex.Message;
            result.ForeColor = UiPalette.Danger;
            return false;
        }
    }

    private void SaveButton_Click(object? sender, EventArgs e)
    {
        if (_workspace is null || _profile is null) return;

        // 用户可能在上次计算后又改了表格或零点，保存前必须按最新输入重新计算。
        if (!Fit())
        {
            return;
        }

        try
        {
            _workspace.SaveCalibration(_profile);
            result.Text += "；已保存。";
        }
        catch (Exception ex)
        {
            result.Text = "保存失败：" + ex.Message;
        }
    }

    private void ImportButton_Click(object? sender, EventArgs e)
    {
        if (_workspace is null) return;
        using var dialog = new OpenFileDialog { Filter = "旧标定文件 (*.conf)|*.conf|所有文件 (*.*)|*.*" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            _workspace.ImportLegacyCalibration(dialog.FileName);
            LoadChannel();
            result.Text = "旧 .conf 已导入。格式依据旧工程源码实现，仍需真实样例验收。";
        }
        catch (Exception ex)
        {
            result.Text = "导入失败：" + ex.Message;
        }
    }

    private void ExportButton_Click(object? sender, EventArgs e)
    {
        if (_workspace is null) return;
        using var dialog = new SaveFileDialog
        {
            Filter = "旧标定文件 (*.conf)|*.conf",
            DefaultExt = "conf",
            AddExtension = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            _workspace.ExportLegacyCalibration(dialog.FileName);
            result.Text = "标定文件已导出。";
        }
        catch (Exception ex)
        {
            result.Text = "导出失败：" + ex.Message;
        }
    }

    // 工作区比页面存活更久，释放页面时必须解除采样通知。
    private void Calibration_Disposed(object? sender, EventArgs e)
    {
        Disposed -= Calibration_Disposed;
        if (_workspace is not null)
            _workspace.SampleRecorded -= Workspace_SampleRecorded;
    }

    private static bool TryNumber(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
        double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value);
}
