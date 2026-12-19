using System.ComponentModel;
using System.Globalization;
using System.Text;

namespace Page_switching.panel;

// 查看参数和复制诊断不改变控制权，也不向 PLC 写入配置或运动命令。
public partial class MachineDiagnosticsPage : UserControl
{
    // 此时间只限制状态帧读取。四轴参数由轴服务另行限时，包含等待通信锁的时间。
    private const int DIAGNOSTIC_FRAME_TIMEOUT_MS = 5000;

    private readonly AxisService? _axisService;
    private readonly CancellationTokenSource _lifetime = new();

    public MachineDiagnosticsPage() : this(null) { }

    public MachineDiagnosticsPage(AxisService? axisService)
    {
        InitializeComponent();
        _axisService = axisService;
        diagnosticTextBox.Text = $"上位机版本：{MachineDiagnosticsSnapshot.SoftwareVersion}\r\n尚未读取 PLC 诊断。";
    }

    // 缓存页面每次显示时读取一次；隐藏页面不主动发起诊断请求。
    protected override async void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible || LicenseManager.UsageMode == LicenseUsageMode.Designtime || DesignMode)
        {
            return;
        }

        if (_axisService is not null)
        {
            await RefreshDiagnosticsAsync();
        }
    }

    internal event EventHandler? BackRequested;
    private void BackButton_Click(object? sender, EventArgs e) => BackRequested?.Invoke(this, e);

    // 主窗体退出时先取消只读请求，再释放共享轴服务。
    internal void CancelRequests()
    {
        if (!_lifetime.IsCancellationRequested) _lifetime.Cancel();
    }

    private async void RefreshButton_Click(object? sender, EventArgs e) => await RefreshDiagnosticsAsync();

    private async Task RefreshDiagnosticsAsync()
    {
        // 自动刷新和手动点击共用这个入口，上一轮结束前不再提交读取。
        if (_axisService is null || !refreshButton.Enabled)
        {
            return;
        }

        refreshButton.Enabled = false;
        copyButton.Enabled = false;
        parametersGrid.Rows.Clear(); // 读失败不能沿用上次成功参数。
        diagnosticTextBox.Text = "正在读取 PLC 版本和状态……";
        try
        {
            MachineDiagnosticsSnapshot snapshot;
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token))
            {
                timeout.CancelAfter(DIAGNOSTIC_FRAME_TIMEOUT_MS);
                snapshot = await _axisService.ReadDiagnosticFrameAsync(timeout.Token);
            }
            if (IsDisposed || Disposing || _lifetime.IsCancellationRequested) return;
            // 参数读取等待期间先显示已读到的状态，参数失败时保留状态快照。
            ApplySnapshot(snapshot);
            diagnosticTextBox.AppendText("正在读取四轴参数……");
            try
            {
                var limits = await _axisService.ReadDiagnosticParametersAsync(_lifetime.Token);
                snapshot = snapshot with { Limits = limits };
            }
            catch (Exception ex) when (!_lifetime.IsCancellationRequested)
            {
                snapshot = snapshot with { ParameterError = AdsDiagnostics.DescribeException(ex) };
            }
            if (IsDisposed || Disposing || _lifetime.IsCancellationRequested) return;
            ApplySnapshot(snapshot);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // 主窗体退出时主动取消，仍由 finally 恢复未释放的控件。
            return;
        }
        catch (Exception ex)
        {
            if (!IsDisposed && !Disposing)
            {
                string failure_message = $"上位机版本：{MachineDiagnosticsSnapshot.SoftwareVersion}"
                    + $"\r\n读取时间：{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}"
                    + $"\r\n诊断读取失败：{ex.Message}";

                string? last_wave_failure = _axisService.LastWaveFailure;
                if (!string.IsNullOrWhiteSpace(last_wave_failure))
                {
                    failure_message += "\r\n最近一次造波操作失败记录：" + last_wave_failure;
                }

                diagnosticTextBox.Text = failure_message;
                OperationJournal.Record("运行诊断", diagnosticTextBox.Text);
            }
        }
        finally
        {
            if (!IsDisposed && !Disposing)
            {
                refreshButton.Enabled = true;
                copyButton.Enabled = true;
            }
        }
    }

    internal void ApplySnapshot(MachineDiagnosticsSnapshot snapshot)
    {
        parametersGrid.Rows.Clear();
        // 失败记录只由服务保存；复制使用已显示的文字，不再读取或另存第二份记录。
        diagnosticTextBox.Text = snapshot.Format(_axisService?.LastWaveFailure);
        if (snapshot.Limits is null)
        {
            return;
        }

        for (int i = 0; i < snapshot.Limits.Length; i++)
        {
            int axis_number = i + 1;
            var limits = snapshot.Limits[i];
            parametersGrid.Rows.Add(
                axis_number,
                Number(limits.MinPosition),
                Number(limits.MaxPosition),
                Number(limits.MaxVelocity),
                Number(limits.MaxAcceleration),
                Number(limits.StopDeceleration),
                Number(limits.StartTolerance),
                Number(limits.InitVelocity));
        }
    }

    // G17 保留诊断所需精度，复制内容与屏幕同一份快照。
    private static string Number(double value) => value.ToString("G17", CultureInfo.InvariantCulture);

    internal string BuildDiagnosticText()
    {
        var text = new StringBuilder(diagnosticTextBox.Text);
        text.AppendLine().AppendLine("四轴参数（PLC/NC 原始单位）");
        // 按屏幕表格顺序复制，使用制表符分列，便于粘贴到电子表格。
        var headers = new List<string>();
        foreach (DataGridViewColumn column in parametersGrid.Columns)
        {
            headers.Add(column.HeaderText);
        }
        text.AppendLine(string.Join("\t", headers));

        foreach (DataGridViewRow row in parametersGrid.Rows)
        {
            var values = new List<string>();
            foreach (DataGridViewCell cell in row.Cells)
            {
                values.Add(cell.Value?.ToString() ?? "--");
            }
            text.AppendLine(string.Join("\t", values));
        }
        return text.ToString();
    }

    private void CopyButton_Click(object? sender, EventArgs e)
    {
        try
        {
            Clipboard.SetText(BuildDiagnosticText());
            OperationJournal.Record("运行诊断", "已复制本次诊断和四轴只读参数。");
        }
        catch (Exception ex) { OperationJournal.Record("运行诊断", "复制失败：" + ex.Message); }
    }
}
