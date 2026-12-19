namespace Page_switching;

// 只显示后台快照；复制不会重新采样、申请控制权或发运动命令。
public partial class AxisMonitoringSummaryControl : UserControl
{
    private const string EMPTY_REPORT_TEXT = "尚无本软件发起的运行统计。\r\n"
        + "管理员可在系统配置中设置独立监测阈值；未配置不阻断造波。";

    public AxisMonitoringSummaryControl()
    {
        InitializeComponent();
    }

    internal void ApplyReport(AxisMonitoringReport? report)
    {
        string text = EMPTY_REPORT_TEXT;
        if (report is not null)
        {
            text = report.Format();
        }

        // 自动页会周期刷新。内容没变时保留用户的滚动位置和文字选区。
        if (reportTextBox.Text != text)
        {
            reportTextBox.Text = text;
        }

        // 有报告就允许复制，包括说明未统计原因的报告。
        copyButton.Enabled = report is not null;
    }

    internal string BuildReportText() => reportTextBox.Text;

    private void CopyButton_Click(object? sender, EventArgs e)
    {
        try
        {
            string text = BuildReportText();
            Clipboard.SetText(text);
        }
        catch (Exception ex)
        {
            OperationJournal.Record("运行超限统计", "复制报告失败：" + ex.Message);
        }
    }
}
