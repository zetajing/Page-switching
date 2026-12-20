using System.Globalization;
using InduLink.Storage;
using Page_switching;

namespace Page_switching.panel
{
    public partial class Wave_Height_Meter : UserControl
    {
        private const int PREVIEW_CAPACITY = 1000;
        private const int DEFAULT_PORT = 502;
        private const int DEFAULT_SAMPLE_RATE_HZ = 50;
        private const int DEFAULT_SAMPLE_LIMIT = 4096;
        private readonly List<double> _previewSamples = new(PREVIEW_CAPACITY);
        private readonly CancellationTokenSource _lifetimeCancellation = new();
        private WaveDataWorkspace? _workspace;
        private WaveCaptureManifest? _lastSession;

        private WaveHeightMeterClient? _client;
        private bool _connecting;
        private bool _disposed;
        private bool _autoStopping;
        private long _totalSamplesReceived;

        public Wave_Height_Meter()
        {
            InitializeComponent();
            if (System.ComponentModel.LicenseManager.UsageMode != System.ComponentModel.LicenseUsageMode.Designtime)
            {
                _workspace = WaveDataWorkspace.Shared;
                LoadSettings();
                UpdateConnectionControls();
            }

            Disposed += WaveHeightMeter_Disposed;
        }

        // Designer 和父窗体可能重复释放；会话和任务对象只清理一次。
        private void WaveHeightMeter_Disposed(object? sender, EventArgs e)
        {
            if (_disposed) return;
            _disposed = true;
            _lifetimeCancellation.Cancel();
            _client?.Dispose();
            _client = null;
            // 结束文件失败也继续释放页面资源，错误写入主窗体操作日志。
            CompleteSession();
            _lifetimeCancellation.Dispose();
        }

        private void LoadSettings()
        {
            _ipAddressInput.Text =
                ReadSetting("WaveHeightMeterIp", "192.168.0.7");
            SetNumericValue(
                _portInput,
                ReadIntegerSetting("WaveHeightMeterPort", DEFAULT_PORT));
            SetNumericValue(
                _sampleRateInput,
                ReadIntegerSetting(
                    "WaveHeightMeterSampleRateHz",
                    DEFAULT_SAMPLE_RATE_HZ));
            _sampleRateLabel.Text =
                $"CH1 · {_sampleRateInput.Value:0} Hz";
            SetNumericValue(
                _sampleLimitInput,
                ReadIntegerSetting(
                    "WaveHeightMeterSampleCount",
                    DEFAULT_SAMPLE_LIMIT));
        }

        private async void ConnectButton_Click(object? sender, EventArgs e)
        {
            if (_connecting || _client?.IsConnected == true)
            {
                return;
            }
            if (!channel1Selector.Checked)
            {
                _connectionStatusLabel.Text = "请先选择已验证的 CH1 通道。";
                return;
            }

            _connecting = true;
            _autoStopping = false;
            _totalSamplesReceived = 0;
            _sampleCountLabel.Text = "0";
            _latestValueLabel.Text = "--";
            channel1Selector.Text = "CH1\r\n等待采集";
            _previewSamples.Clear();
            _waveformPreview.ClearSamples();
            UpdateConnectionControls();
            _connectionStatusLabel.Text = "正在连接并启动采集…";
            _connectionStatusLabel.ForeColor = UiPalette.Primary;

            var client = new WaveHeightMeterClient();
            _client?.Dispose();
            _client = client;
            client.SampleReceived += Client_SampleReceived;
            client.ConnectionLost += Client_ConnectionLost;
            client.ProtocolDiagnostic += Client_ProtocolDiagnostic;

            try
            {
                string ip_address = _ipAddressInput.Text.Trim();
                int port = decimal.ToInt32(_portInput.Value);
                int sample_rate_hz =
                    decimal.ToInt32(_sampleRateInput.Value);
                int[] channels = { 1 };
                string device_address =
                    ip_address + ":" + port;

                // 先创建本地记录，再启动设备，避免首帧到达时采集文件尚未就绪。
                _lastSession = _workspace?.StartSession(device_address, sample_rate_hz, channels);
                await client.ConnectAsync(
                    ip_address,
                    port,
                    sample_rate_hz,
                    channels,
                    _lifetimeCancellation.Token);

                if (!IsDisposed)
                {
                    _connectionStatusLabel.Text = "设备已连接，正在接收数据";
                    _connectionStatusLabel.ForeColor = UiPalette.Success;
                    _sampleRateLabel.Text = $"CH1 · {_sampleRateInput.Value:0} Hz";
                }
            }
            catch (OperationCanceledException) when (_disposed)
            {
                // 页面关闭时已取消连接并释放客户端，不再更新控件。
                return;
            }
            catch (Exception ex)
            {
                CompleteSession();
                client.Dispose();
                if (ReferenceEquals(_client, client))
                {
                    _client = null;
                }

                if (!IsDisposed)
                {
                    _connectionStatusLabel.Text = "连接失败：" + ex.Message;
                    _connectionStatusLabel.ForeColor = UiPalette.Danger;
                }
            }
            finally
            {
                _connecting = false;
                if (!IsDisposed)
                {
                    UpdateConnectionControls();
                }
            }
        }

        // 只记录诊断；日志显示失败不能中断 TCP 接收，原有采集与协议处理保持在客户端中。
        private void Client_ProtocolDiagnostic(object? sender, string message)
        {
            System.Diagnostics.Debug.WriteLine("浪高仪协议：" + message);
            try
            {
                LogDisplayHelper.ShowMsg("[浪高仪协议] " + message);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("显示浪高仪协议日志失败：" + ex.Message);
            }
        }

        private async void DisconnectButton_Click(object? sender, EventArgs e)
        {
            var client = _client;
            if (client is null)
            {
                return;
            }

            _disconnectButton.Enabled = false;
            _connectionStatusLabel.Text = "正在停止采集并断开…";
            try
            {
                await client.DisconnectAsync();
                if (ReferenceEquals(_client, client))
                {
                    _client = null;
                }

                client.Dispose();
                CompleteSession();
                if (!IsDisposed)
                {
                    _connectionStatusLabel.Text = "设备已断开";
                    _connectionStatusLabel.ForeColor = UiPalette.Muted;
                }
            }
            catch (Exception ex)
            {
                CompleteSession();
                if (!IsDisposed)
                {
                    _connectionStatusLabel.Text = "断开时发生错误：" + ex.Message;
                    _connectionStatusLabel.ForeColor = UiPalette.Danger;
                }
            }
            finally
            {
                if (!IsDisposed)
                {
                    UpdateConnectionControls();
                }
            }
        }

        private void SaveSettingsButton_Click(object? sender, EventArgs e)
        {
            try
            {
                var ipAddress = _ipAddressInput.Text.Trim();
                if (!System.Net.IPAddress.TryParse(ipAddress, out _))
                {
                    throw new InvalidOperationException("请输入有效的 IPv4 或 IPv6 地址。");
                }

                AppSettings.Save(
                    ("WaveHeightMeterIp", ipAddress),
                    ("WaveHeightMeterPort", decimal.ToInt32(_portInput.Value)),
                    ("WaveHeightMeterSampleRateHz", decimal.ToInt32(_sampleRateInput.Value)),
                    ("WaveHeightMeterSampleCount", decimal.ToInt32(_sampleLimitInput.Value)));
                _connectionStatusLabel.Text = "浪高仪参数已保存到 appsettings.json";
                _connectionStatusLabel.ForeColor = UiPalette.Success;
            }
            catch (Exception ex)
            {
                _connectionStatusLabel.Text = "保存参数失败：" + ex.Message;
                _connectionStatusLabel.ForeColor = UiPalette.Danger;
            }
        }

        private void Client_SampleReceived(object? sender, WaveHeightSampleEventArgs e)
        {
            // TCP 接收线程只提交回调。等 UI 真正执行时，原连接可能已经断开或被替换。
            PostToUi(() =>
            {
                bool is_current_client = ReferenceEquals(sender, _client);
                if (!is_current_client || _autoStopping || _workspace?.ActiveSession is null)
                {
                    return;
                }

                RecordAndDisplaySample(e);
            });
        }

        private void Client_ConnectionLost(object? sender, WaveHeightConnectionLostEventArgs e)
        {
            PostToUi(() =>
            {
                if (!ReferenceEquals(sender, _client))
                {
                    return;
                }

                _connectionStatusLabel.Text = e.Error is null
                    ? "设备连接已关闭"
                    : "连接中断：" + e.Error.Message;
                _connectionStatusLabel.ForeColor = UiPalette.Danger;
                CompleteSession();
                UpdateConnectionControls();
            });
        }

        private void RecordAndDisplaySample(WaveHeightSampleEventArgs sample)
        {
            if (IsDisposed || _disposed)
            {
                return;
            }

            if (sample.Channel != 1)
            {
                System.Diagnostics.Debug.WriteLine($"忽略未验证通道 CH{sample.Channel} 的数据。");
                return;
            }

            // 先写入采集任务，记录失败时停止接收，不递增页面计数。
            WaveSample recorded;
            try
            {
                recorded = _workspace!.RecordRawSample(sample.Channel, sample.Timestamp, sample.RawCount);
            }
            catch (Exception ex)
            {
                _connectionStatusLabel.Text = "本地记录失败：" + ex.Message;
                _connectionStatusLabel.ForeColor = UiPalette.Danger;
                _ = DisconnectForStorageFailureAsync();
                return;
            }

            _totalSamplesReceived++;
            _latestValueLabel.Text = sample.RawCount.ToString("N0", CultureInfo.CurrentCulture);
            channel1Selector.Text = $"CH1\r\n{sample.RawCount:N0}";
            _sampleCountLabel.Text = _totalSamplesReceived.ToString("N0", CultureInfo.CurrentCulture);

            // 有标定结果时曲线显示毫米，否则显示原始计数。顶部数值始终保留原始读数。
            double preview_value;
            string preview_unit;
            if (recorded.CalibratedValue.HasValue)
            {
                preview_value = recorded.CalibratedValue.Value;
                preview_unit = "mm";
                latestValueDetail.Text = $"标定水位 {preview_value:0.####} mm";
            }
            else
            {
                preview_value = sample.RawCount;
                preview_unit = "count";
                latestValueDetail.Text = "未标定 · 16 位无符号计数";
            }

            // 只移除预览中的旧点，采集文件保留完整记录。
            _previewSamples.Add(preview_value);
            if (_previewSamples.Count > PREVIEW_CAPACITY)
            {
                _previewSamples.RemoveAt(0);
            }

            // 横轴需要相邻采样点的时间间隔。例如 50 Hz 对应 0.02 秒。
            double sample_rate_hz = decimal.ToDouble(_sampleRateInput.Value);
            double sample_interval_seconds = 1.0 / sample_rate_hz;
            _waveformPreview.UnitText = preview_unit;
            _waveformPreview.SetSamples(_previewSamples, sample_interval_seconds);
            _chartStatusLabel.Text =
                $"累计收到 {_totalSamplesReceived:N0} 点 · 显示最近 {PREVIEW_CAPACITY:N0} 点";
            bool reached_sample_limit =
                _totalSamplesReceived >= _sampleLimitInput.Value;
            if (!_autoStopping && reached_sample_limit)
            {
                _autoStopping = true;
                DisconnectButton_Click(this, EventArgs.Empty);
            }
        }

        private void ClearButton_Click(object? sender, EventArgs e)
        {
            _previewSamples.Clear();
            _latestValueLabel.Text = "--";
            _chartStatusLabel.Text = "预览已清空；采集记录保留在本地文件";
            _waveformPreview.ClearSamples();
        }

        private void ExportButton_Click(object? sender, EventArgs e)
        {
            var manifest = _workspace?.ActiveSession ?? _lastSession;
            if (manifest is null || manifest.SampleCount == 0 || !File.Exists(manifest.CsvPath))
            {
                _connectionStatusLabel.Text = "当前没有可导出的采样数据";
                _connectionStatusLabel.ForeColor = UiPalette.Warning;
                return;
            }

            using var dialog = new SaveFileDialog
            {
                AddExtension = true,
                DefaultExt = "csv",
                FileName = $"WaveHeight_{DateTime.Now:yyyyMMdd_HHmmss}.csv",
                Filter = "CSV 文件 (*.csv)|*.csv|所有文件 (*.*)|*.*",
                OverwritePrompt = true,
                Title = "导出浪高仪原始数据"
            };

            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }

            try
            {
                // 将文件刷新放在异常处理内，磁盘错误以状态提示呈现。
                _workspace?.FlushActiveSession();
                File.Copy(manifest.CsvPath, dialog.FileName, true);
                _connectionStatusLabel.Text = $"已导出 {manifest.SampleCount:N0} 个采样点";
                _connectionStatusLabel.ForeColor = UiPalette.Success;
            }
            catch (Exception ex)
            {
                _connectionStatusLabel.Text = "导出失败：" + ex.Message;
                _connectionStatusLabel.ForeColor = UiPalette.Danger;
            }
        }

        private async Task DisconnectForStorageFailureAsync()
        {
            if (_autoStopping) return;
            _autoStopping = true;
            var client = _client;
            if (client is not null)
            {
                try
                {
                    await client.DisconnectAsync();
                }
                catch (Exception ex)
                {
                    // 保留页面上的首次存储错误，另记断开失败原因。
                    System.Diagnostics.Debug.WriteLine("采集文件写入失败后断开浪高仪异常：" + ex);
                }
            }
            CompleteSession();
            if (!IsDisposed) UpdateConnectionControls();
        }

        private void CompleteSession()
        {
            try
            {
                var completed = _workspace?.EndSession();
                if (completed is null) return;
                _lastSession = completed;
                if (!_disposed) _ = SynchronizeSessionAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("结束采集文件失败：" + ex);
                OperationJournal.Record("浪高监测", "结束本地记录失败：" + ex.Message);
                if (!IsDisposed)
                    _connectionStatusLabel.Text = "结束本地记录失败：" + ex.Message;
            }
        }

        private async Task SynchronizeSessionAsync()
        {
            try
            {
                if (_workspace is not null)
                {
                    await _workspace.SynchronizeSessionsAsync(_lifetimeCancellation.Token);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("采集记录待同步：" + ex.Message);
            }
        }

        private void PostToUi(Action action)
        {
            if (_disposed || IsDisposed)
            {
                return;
            }

            try
            {
                if (InvokeRequired)
                {
                    BeginInvoke(action);
                }
                else
                {
                    action();
                }
            }
            catch (InvalidOperationException ex)
            {
                // 接收线程提交回调时，页面句柄可能已关闭。
                System.Diagnostics.Debug.WriteLine("浪高仪页面更新失败：" + ex.Message);
            }
        }

        private void UpdateConnectionControls()
        {
            bool connected = _client?.IsConnected == true;
            bool can_edit_settings = !_connecting && !connected;
            _connectButton.Enabled = can_edit_settings;
            _disconnectButton.Enabled = connected && !_connecting;
            _ipAddressInput.Enabled = can_edit_settings;
            _portInput.Enabled = can_edit_settings;
            _sampleRateInput.Enabled = can_edit_settings;
            _sampleLimitInput.Enabled = can_edit_settings;
            _saveSettingsButton.Enabled = can_edit_settings;
            channel1Selector.Enabled = can_edit_settings;
        }

        private static void SetNumericValue(AntdUI.InputNumber input, int value)
        {
            input.Value = Math.Clamp(value, decimal.ToInt32(input.Minimum ?? 0M), decimal.ToInt32(input.Maximum ?? decimal.MaxValue));
        }

        private static string ReadSetting(string key, string fallback) =>
            AppSettings.Read(key)?.Trim() is { Length: > 0 } value ? value : fallback;

        private static int ReadIntegerSetting(string key, int fallback) =>
            int.TryParse(AppSettings.Read(key), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out var value) ? value : fallback;
    }
}
