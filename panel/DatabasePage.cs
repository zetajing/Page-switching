using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.Text;

namespace Page_switching.panel;

// 查询和导出只读；配置及建表仍在管理员的系统配置页面。
public partial class DatabasePage : UserControl
{
    private const int DEFAULT_QUERY_DAYS = 7;
    private const int QUERY_TIMEOUT_SECONDS = 20;
    private readonly CancellationTokenSource _requests = new();
    private bool _busy;
    internal event EventHandler? BackRequested;

    public DatabasePage()
    {
        InitializeComponent();
        kindPicker.Items.AddRange(DatabaseStore.Names);
        kindPicker.SelectedIndex = 0;
        fromDate.Value = DateTime.Today.AddDays(-DEFAULT_QUERY_DAYS);
        toDate.Value = DateTime.Now;
        VisibleChanged += DatabasePage_VisibleChanged;
    }

    private void DatabasePage_VisibleChanged(object? sender, EventArgs e)
    {
        if (LicenseManager.UsageMode == LicenseUsageMode.Designtime) return;
        statusTimer.Enabled = Visible;
        if (Visible) UpdateSyncStatus();
    }

    private void StatusTimer_Tick(object? sender, EventArgs e) => UpdateSyncStatus();
    private void UpdateSyncStatus()
    {
        // 页面只读取共享状态，不在定时器中启动同步。
        var sync_service = DatabaseSyncService.Shared;
        string message = "数据库同步：" + sync_service.Status;
        if (sync_service.LastSuccess.HasValue)
        {
            message += $"；最近成功：{sync_service.LastSuccess.Value.ToLocalTime():yyyy-MM-dd HH:mm:ss}";
        }

        string? archive_error = DatabaseArchive.LastError;
        if (!string.IsNullOrWhiteSpace(archive_error))
        {
            message += "；" + archive_error;
        }
        syncStatus.Text = message;
    }

    private void BackButton_Click(object? sender, EventArgs e) => BackRequested?.Invoke(this, e);
    internal void CancelRequests() => _requests.Cancel();

    // 空表显示操作提示，避免一整块白色区域让人误以为页面没有加载。
    private void Grid_Paint(object? sender, PaintEventArgs e)
    {
        if (grid.Rows.Count != 0) return;
        string message = grid.DataSource is null ? "尚未查询，请选择条件后点击“查询”。" : "当前条件下没有记录，可调整时间或任务编号后重新查询。";
        TextRenderer.DrawText(e.Graphics, message, grid.Font, grid.ClientRectangle, UiPalette.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine
            | TextFormatFlags.PreserveGraphicsClipping | TextFormatFlags.PreserveGraphicsTranslateTransform);
    }

    private async void QueryButton_Click(object? sender, EventArgs e)
    {
        if (_busy) return;
        SetBusy(true);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_requests.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(QUERY_TIMEOUT_SECONDS));
        try
        {
            // 先读取页面输入，再异步查询；查询结果与后续改动的筛选条件分开。
            int record_kind = kindPicker.SelectedIndex;
            DateTimeOffset from_time = new(fromDate.Value);
            DateTimeOffset to_time = new(toDate.Value);
            string task_id = taskId.Text.Trim();

            // 查询使用点击时的筛选条件，避免等待数据库期间输入变化影响结果。
            DataTable rows = await DatabaseStore.QueryAsync(
                record_kind, from_time, to_time, task_id, timeout.Token);

            // 窗口关闭期间返回的结果没有绑定到表格，需要在这里释放。
            if (IsDisposed || _requests.IsCancellationRequested)
            {
                rows.Dispose();
                return;
            }

            var previous = grid.DataSource as DataTable;
            grid.DataSource = rows;
            previous?.Dispose();

            int row_count = rows.Rows.Count;
            if (record_kind == DatabaseStore.POINT_BLOCKS)
            {
                resultStatus.Text = $"显示1块点位，共{row_count}点；这里是预览，不是整份文件。";
            }
            else
            {
                resultStatus.Text = $"显示最近{row_count}条记录（上限500条）。";
            }
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed) resultStatus.Text = "查询已取消或超时。";
        }
        catch (Exception ex)
        {
            if (!IsDisposed) resultStatus.Text = "查询失败：" + ex.Message;
        }
        finally
        {
            if (!IsDisposed) SetBusy(false);
        }
    }

    private async void SyncButton_Click(object? sender, EventArgs e)
    {
        if (_busy) return;
        SetBusy(true);
        try
        {
            await DatabaseSyncService.Shared.SynchronizeAsync(_requests.Token);
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed) resultStatus.Text = "同步已取消。";
        }
        catch (Exception ex)
        {
            if (!IsDisposed) resultStatus.Text = "同步失败，本地归档保留：" + ex.Message;
        }
        finally
        {
            if (!IsDisposed)
            {
                SetBusy(false);
                UpdateSyncStatus();
            }
        }
    }

    // 导出当前查询结果，避免把截断的预览误写为完整历史。
    private void ExportButton_Click(object? sender, EventArgs e)
    {
        if (grid.DataSource is not DataTable table || table.Rows.Count == 0)
        {
            resultStatus.Text = "请先查询到记录。";
            return;
        }
        using var dialog = new SaveFileDialog { Filter = "查询结果 (*.csv)|*.csv", FileName = "数据库查询.csv" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            WriteQueryCsv(table, dialog.FileName);
            resultStatus.Text = "已导出当前查询结果：" + dialog.FileName;
            OperationJournal.Record("数据库", resultStatus.Text);
        }
        catch (Exception ex)
        {
            resultStatus.Text = "导出失败：" + ex.Message;
        }
    }
    private static void WriteQueryCsv(DataTable table, string path)
    {
        using var writer = new StreamWriter(path, false, new UTF8Encoding(true));
        var fields = new List<string>(table.Columns.Count);
        foreach (DataColumn column in table.Columns)
        {
            fields.Add(Quote(column.ColumnName));
        }
        writer.WriteLine(string.Join(",", fields));

        foreach (DataRow row in table.Rows)
        {
            fields.Clear();
            foreach (object? value in row.ItemArray)
            {
                string text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
                fields.Add(Quote(text));
            }
            writer.WriteLine(string.Join(",", fields));
        }
    }

    // JSON 中的双引号写成两个双引号，整列加引号保护逗号和换行。
    private static string Quote(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
    private void SetBusy(bool busy)
    {
        _busy = busy;
        queryButton.Enabled = !busy;
        syncButton.Enabled = !busy;
        exportButton.Enabled = !busy;
        filters.Enabled = !busy;
    }
}
