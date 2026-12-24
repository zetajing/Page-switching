namespace Page_switching.panel
{
    public partial class CustomSpectrumPage : UserControl
    {
        // Designer 重载可能重复释放页面，先解除事件，取消和释放只执行一次。
        private void DisposeLifetime(object? sender, EventArgs e)
        {
            Disposed -= DisposeLifetime;
            _lifetime.Cancel();
            _lifetime.Dispose();
        }
        private readonly CancellationTokenSource _lifetime = new();
        private bool _busy;

        public CustomSpectrumPage()
        {
            InitializeComponent();
            // 设计预览和运行时均保留原默认选项，不依赖设计器序列化。
            theoryInput.SelectedIndex = 0;
            sideInput.SelectedIndex = 0;
            modeInput.SelectedIndex = 0;
            if (System.ComponentModel.LicenseManager.UsageMode == System.ComponentModel.LicenseUsageMode.Designtime) return;
            Disposed += DisposeLifetime;
        }

        private void SpectrumBrowse_Click(object? sender, EventArgs e)
        {
            using var dialog = new OpenFileDialog { Filter = "自定义波谱 (*.dat)|*.dat|所有文件 (*.*)|*.*" };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            spectrumPath.Text = dialog.FileName;
            Preview();
        }

        private void OutputBrowse_Click(object? sender, EventArgs e)
        {
            using var dialog = new SaveFileDialog
            {
                Filter = "造波信号 (*.csv)|*.csv",
                DefaultExt = "csv",
                AddExtension = true
            };
            if (dialog.ShowDialog(this) == DialogResult.OK) outputPath.Text = dialog.FileName;
        }

        private void PreviewButton_Click(object? sender, EventArgs e) => Preview();

        private (double[] Frequency, double[] Density) ReadSpectrum()
        {
            var rows = File.ReadAllLines(spectrumPath.Text).Where(x => !string.IsNullOrWhiteSpace(x)).Skip(1)
                .Select(WaveSeriesFile.Fields).ToArray();
            if (rows.Length < 2 || rows.Any(x => x.Length < 2)) throw new InvalidDataException("波谱需有表头及至少两行频率/谱密度。");
            var f = rows.Select(x => WaveSeriesFile.Number(x[0])).ToArray();
            var s = rows.Select(x => WaveSeriesFile.Number(x[1])).ToArray();
            if (f.Any(x => x < 0) || s.Any(x => x < 0) || f.Zip(f.Skip(1), (a, b) => b <= a).Any(x => x))
                throw new InvalidDataException("频率应非负且严格递增，谱密度应非负。");
            return (f, s);
        }

        private void Preview()
        {
            try
            {
                var spectrum = ReadSpectrum();
                plot.HorizontalCaption = "Frequency (Hz)";
                plot.VerticalCaption = "S(f) (m²·s)";
                plot.FirstCaption = "输入谱";
                plot.SetSeries(spectrum.Frequency, spectrum.Density, []);
                status.Text = $"已读取 {spectrum.Frequency.Length} 个频率点。";
                OperationJournal.Record("自定义谱", spectrumPath.Text + "；" + status.Text);
            }
            catch (Exception ex)
            {
                status.Text = "波谱读取失败：" + ex.Message;
                OperationJournal.Record("自定义谱", status.Text);
            }
        }

        private async void RunButton_Click(object? sender, EventArgs e)
        {
            if (_busy) return;
            _busy = true;
            options.Enabled = false;
            try
            {
                ReadSpectrum();
                var source = Path.GetFullPath(spectrumPath.Text);
                var destination = Path.GetFullPath(outputPath.Text);
                if (string.Equals(source, destination, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("输出路径不能覆盖输入谱。");
                // WP-7 按位置读取参数。沿用旧文件的固定值和顺序，小数点统一使用英文句点。
                var culture = System.Globalization.CultureInfo.InvariantCulture;
                var prefix = new[]
                {
                    depthInput.Value.ToString(culture),
                    "90", "0", "0",
                    absorbInput.Checked ? "0.002" : stepInput.Value.ToString(culture),
                    countInput.Value.ToString(culture),
                    angleInput.Value.ToString(culture),
                    frequencyInput.Value.ToString(culture),
                    periodInput.Value.ToString(culture),
                    modeInput.SelectedIndex == 0 ? "2" : "3",
                    seedInput.Value.ToString(culture),
                    (theoryInput.SelectedIndex + 1).ToString(),
                    (sideInput.SelectedIndex + 1).ToString()
                };
                status.Text = "正在调用WP-7.exe……";
                await LegacyProgramRunner.RunAsync("WP-7.exe", "BasicParameters_user.dat", work =>
                {
                    var input = Path.Combine(work, "InputSpectra.dat");
                    File.Copy(source, input);
                    return [.. prefix, Path.Combine(work, "output.csv"), input];
                }, destination, _lifetime.Token);
                if (IsDisposed) return;
                var result = LegacyWaveSignal.Read(destination);
                plot.HorizontalCaption = "Time (s)";
                plot.VerticalCaption = "造波板位移(mm)";
                plot.FirstCaption = "生成信号";
                plot.SetSeries(Enumerable.Range(0, result.Displacement.Length).Select(i => i * result.Interval).ToArray(),
                    result.Displacement, []);
                status.Text = $"生成完成：{result.Displacement.Length:N0}点；{destination}";
                OperationJournal.Record("自定义谱", status.Text);
            }
            catch (Exception ex)
            {
                if (!IsDisposed) status.Text = "生成失败：" + ex.Message;
                OperationJournal.Record("自定义谱", ex.Message);
            }
            finally
            {
                _busy = false;
                if (!IsDisposed) options.Enabled = true;
            }
        }
    }
}
