using System.Data;
using System.Diagnostics;
using Page_switching.panel;

namespace Page_switching
{
    // 主窗体的操作日志部分；与 main_page.cs 是同一个 Mainpage 实例。
    public partial class Mainpage
    {
        // 按控件的 Name 识别结果标签，避免普通标题和实时数值每次变化都写入日志。
        private static readonly HashSet<string> ResultLabels = new()
        {
            "regularStatusLabel", "irregularStatusLabel",
            "result", "status", "_hintLabel", "_connectionStatusLabel"
        };

        // 先接入日志通知，后续服务和页面初始化产生的记录也能被主窗体接收。
        private void InitializeOperationJournal()
        {
            if (!_recordOperations)
            {
                return;
            }

            operationPathLabel.Text = "日志保存位置：" + OperationJournal.DirectoryPath;
            OperationJournal.EntryAdded += AddOperationEntry;
            OperationJournal.Record("系统", "程序启动");
        }

        // 仅在页面创建后注册一次，切页时复用原页面和事件。
        private void RegisterPageLogging()
        {
            if (!_recordOperations)
            {
                return;
            }

            foreach (var page in _pages)
            {
                TrackActions(page, page);
            }
        }

        // OperationJournal 负责写文件和归档。主窗体收到通知时只更新保存位置。
        private void AddOperationEntry(string entry)
        {
            if (_closing || IsDisposed || Disposing)
            {
                return;
            }

            // 后台服务也会写日志，更新标签前先切回界面线程。
            if (InvokeRequired)
            {
                PostToUi(() => AddOperationEntry(entry));
                return;
            }

            operationPathLabel.Text = "日志保存位置：" + OperationJournal.DirectoryPath;
        }

        private void OpenOperationFolderButton_Click(object? sender, EventArgs e)
        {
            try
            {
                string directory = OperationJournal.DirectoryPath;
                Directory.CreateDirectory(directory);
                Process.Start(new ProcessStartInfo(directory) { UseShellExecute = true });
                OperationJournal.Record("操作记录", "已打开日志目录");
            }
            catch (Exception ex)
            {
                OperationJournal.Record("操作记录", "打开目录失败：" + ex.Message);
            }
        }

        // 页面中可能嵌套多个容器。跳过某个控件的日志时，仍要检查它内部的子控件。
        private static void TrackActions(UserControl page, Control parent)
        {
            string page_name = GetPageName(page);
            foreach (Control control in parent.Controls)
            {
                RegisterControlLogging(page, page_name, control);
                TrackActions(page, control);
            }
        }

        // 注册时记住所属页面，避免切页后把后台返回的结果记到当前打开的页面。
        private static void RegisterControlLogging(UserControl page, string page_name, Control control)
        {
            switch (control)
            {
                case AntdUI.Button button:
                    // 手动页自行记录轴号、请求和反馈，通用“点击”记录会重复且缺少轴号。
                    if (page is Manual) break;

                    // 其他页面保留原来的过滤规则。
                    bool is_jog = button.Name == "jogNegativeButton" || button.Name == "jogPositiveButton";
                    bool is_view_action = button.Name == "clearLogButton" || button.Name == "resetViewButton";
                    if (is_jog || is_view_action)
                    {
                        break;
                    }

                    button.Click += (_, _) => RecordButtonClick(page_name, button);
                    break;

                case AntdUI.Checkbox checkBox:
                    // 自动跟随和批量标定的勾选变化不写入通用操作日志。
                    if (checkBox.Name == "autoScaleCheckBox" || page is WaveBatchCalibrationPage)
                    {
                        break;
                    }
                    checkBox.CheckedChanged += (_, _) => RecordCheckboxChange(page_name, checkBox);
                    break;

                case AntdUI.Select comboBox:
                    comboBox.SelectedIndexChanged += (_, _) => RecordSelectionChange(page_name, comboBox);
                    break;

                case AntdUI.Radio radioButton:
                    radioButton.CheckedChanged += (_, _) => RecordRadioChange(page_name, radioButton);
                    break;

                case AntdUI.Tabs tabs:
                    tabs.SelectedIndexChanged += (_, _) => RecordTabChange(page_name, tabs);
                    break;

                case AntdUI.Table table:
                    if (page is WaveBatchCalibrationPage)
                    {
                        break;
                    }
                    table.CellEditComplete += (_, e) => RecordTableEdit(page_name, table, e.Record, e.ColumnIndex);
                    break;

                case AntdUI.Label label:
                    if (ShouldTrackResultLabel(page, label))
                    {
                        label.TextChanged += (_, _) => RecordResultChange(page_name, label);
                    }
                    break;
            }
        }

        // 已主动记录结果的页面不再从标签变化重复推断，其他页面保留原有日志。
        private static bool ShouldTrackResultLabel(UserControl page, AntdUI.Label label)
        {
            if (!ResultLabels.Contains(label.Name))
            {
                return false;
            }
            if (page is WaveAnalysisPage || page is SignalCorrectionPage || page is WaveBatchCalibrationPage)
            {
                return false;
            }
            if (page is WaveformPage && label.Name == "status")
            {
                return false;
            }
            return true;
        }

        // 保留原来的换行替换规则，让多行按钮标题在日志中只占一行。
        private static void RecordButtonClick(string pageName, AntdUI.Button button)
        {
            string title = button.Text ?? string.Empty;
            string text = title.Replace("\r", " ").Replace("\n", " ").Trim();
            OperationJournal.Record(pageName, "点击" + text);
        }

        private static void RecordCheckboxChange(string pageName, AntdUI.Checkbox checkBox)
        {
            string text = (checkBox.Text ?? "").Trim();
            string state = checkBox.Checked ? "选中" : "取消";
            OperationJournal.Record(pageName, text + "：" + state);
        }

        // 仅记录用户操作，程序加载选项时不额外产生选择日志。
        private static void RecordSelectionChange(string pageName, AntdUI.Select comboBox)
        {
            bool is_user_selecting = comboBox.HasFocus || comboBox.Expand;
            if (is_user_selecting)
            {
                OperationJournal.Record(pageName, "选择" + comboBox.Text);
            }
        }

        private static void RecordRadioChange(string pageName, AntdUI.Radio radioButton)
        {
            if (radioButton.Checked)
            {
                OperationJournal.Record(pageName, "选择" + radioButton.Text);
            }
        }

        private static void RecordTabChange(string pageName, AntdUI.Tabs tabs)
        {
            OperationJournal.Record(pageName, "切换到" + tabs.SelectedTab?.Text);
        }

        // 只记录 DataTable 对应的数据行。行号按原数据表从 1 开始显示，列号仍从 0 开始。
        private static void RecordTableEdit(string pageName, AntdUI.Table table, object? record, int columnIndex)
        {
            DataRow? row = record as DataRow;
            if (row is null)
            {
                return;
            }

            int row_number = row.Table.Rows.IndexOf(row) + 1;
            string title = table.Columns[columnIndex].Title;
            object edited_value = row[columnIndex];
            OperationJournal.Record(pageName, $"第{row_number}行{title}：{edited_value}");
        }

        private static void RecordResultChange(string pageName, AntdUI.Label label)
        {
            OperationJournal.Record(pageName, label.Text ?? "");
        }
    }
}
