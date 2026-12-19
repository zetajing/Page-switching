using System.Data;

namespace Page_switching.panel
{

    public partial class WaveBatchCalibrationPage : UserControl
    {
        private readonly DataTable pointsRows = new();
        private readonly AntdUI.Checkbox[] _channelChecks;
        // 返回实际通道号 1～6。第 0 列是共同水位，通道号恰好对应各自的原始计数列。
        private IEnumerable<int> GetSelectedChannels()
        {
            for (int i = 0; i < _channelChecks.Length; i++)
            {
                if (_channelChecks[i].Checked)
                {
                    yield return i + 1;
                }
            }
        }

        public WaveBatchCalibrationPage()
        {
            InitializeComponent();
            InitializeTables();
            _channelChecks = [channel1Check, channel2Check, channel3Check, channel4Check, channel5Check, channel6Check];
            // 设计器只加载布局，运行时才绑定标定操作。
            if (System.ComponentModel.LicenseManager.UsageMode == System.ComponentModel.LicenseUsageMode.Designtime) return;
            addButton.Click += (_, _) => AddPoint();
            readButton.Click += (_, _) => ReadSelectedPoint();
            removeButton.Click += (_, _) => RemoveSelectedPoints();
            saveButton.Click += (_, _) => Save();
            foreach (var check in _channelChecks)
                check.CheckedChanged += (_, _) => OperationJournal.Record("批量标定",
                    check.Text + "：" + (check.Checked ? "选中" : "取消"));
            points.CellEditComplete += (_, e) => OperationJournal.Record("批量标定",
                $"{points.Columns[e.ColumnIndex].Title}：{e.Record}");
        }

        private void InitializeTables()
        {
            TableColumns.Initialize(points, pointsRows, true,
                "共同水位(mm)", "CH1原始值", "CH2原始值", "CH3原始值", "CH4原始值", "CH5原始值", "CH6原始值");
            points.EditMode = AntdUI.TEditMode.DoubleClick;
            points.MultipleRows = true;
        }

        internal event EventHandler? BackRequested;
        // 保存成功后通知主窗体，避免单通道页面显示旧系数。
        internal event EventHandler? CalibrationSaved;

        private void BackButton_Click(object? sender, EventArgs e) =>
            BackRequested?.Invoke(this, e);

        // 新行仍保留七列：共同水位加六个文件标定通道。
        private void AddPoint()
        {
            var row = pointsRows.Rows.Add(new object[pointsRows.Columns.Count]);
            FillRaw(row);
            OperationJournal.Record("批量标定", "添加共同水位标定点。");
        }

        private void ReadSelectedPoint()
        {
            var row = points.SelectedsReal().OfType<DataRow>().FirstOrDefault();
            if (row is not null) FillRaw(row);
            OperationJournal.Record("批量标定", "读取最近收到的真实通道原始值。");
        }

        private void RemoveSelectedPoints()
        {
            // 先取出选择结果，再删除行，避免遍历过程中修改同一集合。
            var selected_rows = points.SelectedsReal().OfType<DataRow>().ToArray();
            foreach (var row in selected_rows)
            {
                pointsRows.Rows.Remove(row);
            }
            points.Refresh();
            OperationJournal.Record("批量标定", "删除所选标定点。");
        }

        private void FillRaw(DataRow row)
        {
            foreach (int channel in GetSelectedChannels())
            {
                // 只读取本通道缓存。没有真实计数时保留手工录入的值，不能借用 CH1。
                int? raw_count = WaveDataWorkspace.Shared.GetLatestRaw(channel);
                if (raw_count.HasValue)
                {
                    row[channel] = raw_count.Value;
                }
            }
            points.Refresh();
            status.Text = "已填入收到过的原始值。CH2–6协议待验证，缺少真实值的通道需手工录入；共同水位单位为mm。";
        }

        private void Save()
        {
            try
            {
                points.EditModeClose();
                var workspace = WaveDataWorkspace.Shared;
                var profiles = new List<WaveCalibrationProfile>();

                // 先计算全部选中通道的副本，任一通道输入无效时都不会写入标定文件。
                foreach (int channel in GetSelectedChannels())
                {
                    var profile = workspace.GetCalibration(channel);
                    profile.Points = ReadChannelPoints(channel);
                    profile.Fit();
                    profiles.Add(profile);
                }

                workspace.SaveBatchCalibration(profiles);

                var results = new List<string>();
                foreach (var profile in profiles)
                {
                    results.Add($"CH{profile.Channel} k={profile.Slope:0.######} b={profile.Intercept:0.######}");
                }
                status.Text = "批量标定已保存：" + string.Join("、", results);
                OperationJournal.Record("批量标定", status.Text);
                CalibrationSaved?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                status.Text = "批量标定失败：" + ex.Message;
                OperationJournal.Record("批量标定", status.Text);
            }
        }

        private List<WaveCalibrationPoint> ReadChannelPoints(int channel)
        {
            var channel_points = new List<WaveCalibrationPoint>();
            for (int i = 0; i < pointsRows.Rows.Count; i++)
            {
                DataRow row = pointsRows.Rows[i];
                try
                {
                    string raw_text = Convert.ToString(row[channel]) ?? "";
                    double raw_count = WaveSeriesFile.Number(raw_text);
                    string level_text = Convert.ToString(row[0]) ?? "";
                    double level_mm = WaveSeriesFile.Number(level_text);
                    channel_points.Add(new WaveCalibrationPoint(raw_count, level_mm));
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException($"第{i + 1}行CH{channel}：{ex.Message}", ex);
                }
            }
            return channel_points;
        }
    }
}
