using System.Globalization;

namespace Page_switching
{
    public partial class Manual : UserControl
    {
        private readonly AxisService _axisService;
        private readonly bool _ownsAxisService;
        private readonly System.Windows.Forms.Timer _refreshTimer;
        private readonly CancellationTokenSource _lifetimeCancellation = new();
        private readonly ServoPositionIndicator[] _positionIndicators;
        private readonly AntdUI.Label[] _statusLabels;
        private readonly AntdUI.Label[] _negativeLimitLamps;
        private readonly AntdUI.Label[] _originLamps;
        private readonly AntdUI.Label[] _homedLamps;
        private readonly AntdUI.Label[] _enabledLamps;
        private readonly AntdUI.Label[] _positiveLimitLamps;
        private bool _refreshInProgress;
        private bool _commandInProgress;
        // 停止可以在普通命令等待时继续受理；计数拦截普通命令，版本防止旧结果覆盖新提示。
        private int _stopRequestsInProgress;
        private long _resultVersion;
        // 每根轴独立等待反馈，切轴后不能取消上一根轴的确认。
        private readonly CancellationTokenSource?[] _pendingEnableFeedback;
        private readonly bool[] _expectedEnabled;

        // 按下时保存轴和方向。松手后 _jogActive 变为 false，但确认停稳后才清空 _jogAxis。
        private bool _jogActive;
        private bool _jogPositive;
        private bool _jogStartFailed;
        private bool _jogDirectionSent;
        private bool _jogMotionSeen;
        private double _jogPeakSpeed;
        private double _jogStartPosition;
        private Axis? _jogAxis;
        private CancellationTokenSource? _pendingJogStart;
        private Task _jogStopTask = Task.CompletedTask;
        private string? _jogStopStatus;

        // 选轴后重新读取速度上限，版本号用于排除上一次选轴的迟到结果。
        private decimal? _jogSpeedLimit;
        private long _nextJogLimitRead;
        private int _jogLimitVersion;

        // 供设计器使用；自行创建并管理轴服务。
        public Manual()
            : this(new AxisService(AxisServiceOptions.FromConfiguration()), true)
        {
        }

        // 使用主窗体传入的共享轴服务创建手动页面。
        public Manual(AxisService axisService)
            : this(axisService, false)
        {
        }

        // 初始化手动页面、轴指示器和定时刷新器。
        private Manual(AxisService axisService, bool ownsAxisService)
        {
            _axisService = axisService ?? throw new ArgumentNullException(nameof(axisService));
            _ownsAxisService = ownsAxisService;
            _pendingEnableFeedback = new CancellationTokenSource?[axisService.Axes.Count];
            _expectedEnabled = new bool[axisService.Axes.Count];

            InitializeComponent();
            // 连接栏空间有限；读取错误显示省略号，悬停可查看完整变量和原因。
            lastJogLabel.AutoEllipsis = true;
            lastJogLabel.ShowTooltip = true;
            helperLabel.AutoEllipsis = true;
            helperLabel.ShowTooltip = true;
            connectionStateLabel.AutoEllipsis = true;
            connectionStateLabel.ShowTooltip = true;
            selectedStatusLabel.AutoEllipsis = true;
            selectedStatusLabel.ShowTooltip = true;

            _positionIndicators =
            [
                axis1PositionIndicator,
                axis2PositionIndicator,
                axis3PositionIndicator,
                axis4PositionIndicator
            ];
            _statusLabels =
            [
                axis1StatusLabel,
                axis2StatusLabel,
                axis3StatusLabel,
                axis4StatusLabel
            ];

            foreach (var indicator in _positionIndicators)
            {
                indicator.MinimumPosition = _axisService.MinimumPosition;
                indicator.MaximumPosition = _axisService.MaximumPosition;
                // 手动页只显示数值；显示范围和反馈数值仍沿用原配置。
                indicator.UnitText = string.Empty;
            }

            _negativeLimitLamps = [axis1NegativeLimitLamp, axis2NegativeLimitLamp, axis3NegativeLimitLamp, axis4NegativeLimitLamp];
            _enabledLamps = [axis1EnabledLamp, axis2EnabledLamp, axis3EnabledLamp, axis4EnabledLamp];
            _homedLamps = [axis1HomedLamp, axis2HomedLamp, axis3HomedLamp, axis4HomedLamp];
            _originLamps = [axis1OriginLamp, axis2OriginLamp, axis3OriginLamp, axis4OriginLamp];
            _positiveLimitLamps = [axis1PositiveLimitLamp, axis2PositiveLimitLamp, axis3PositiveLimitLamp, axis4PositiveLimitLamp];

            axisSelector.SelectedIndex = 0;
            _refreshTimer = new System.Windows.Forms.Timer
            {
                Interval = _axisService.RefreshIntervalMilliseconds
            };
            _refreshTimer.Tick += RefreshTimer_Tick;
            VisibleChanged += Manual_VisibilityChanged;
            ParentChanged += Manual_VisibilityChanged;
            Disposed += Manual_Disposed;
            UpdateConnectionState();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            // 最小画布已随 Designer 的 DPI 缩放，缩小窗口后可滚动到全部停止按钮。
            if (pagePanel != null && AutoScrollMinSize != pagePanel.MinimumSize)
                AutoScrollMinSize = pagePanel.MinimumSize;
            base.OnLayout(e);
        }

        // 页面显示时开始刷新，隐藏时停止刷新和正在进行的点动。
        private void Manual_VisibilityChanged(object? sender, EventArgs e)
        {
            if (!Visible || Parent is null || IsDisposed)
            {
                _refreshTimer.Stop();
                _ = StopActiveJogAsync();
                InvalidateJogSpeedLimit();
                return;
            }

            _refreshTimer.Start();
            _ = RefreshValuesAsync();
        }

        // 定时器到期后读取一次四轴状态。
        private async void RefreshTimer_Tick(object? sender, EventArgs e)
        {
            await RefreshValuesAsync();
        }

        // 从轴服务读取最新状态并更新手动页面。
        private async Task RefreshValuesAsync()
        {
            if (IsDisposed || _lifetimeCancellation.IsCancellationRequested)
                return;

            // 停止请求等待 ADS 时不再追加刷新，保留服务现有的串行读写顺序。
            if (_refreshInProgress || _stopRequestsInProgress > 0)
            {
                // 通讯请求仍在等待时，定时器也可以清除已经过期的显示。
                Axis axis = SelectedAxis;
                if (axis.Snapshot.IsFeedbackExpired &&
                    _statusLabels[axis.AxisNumber - 1].Text != AxisSnapshot.FeedbackExpiredText)
                {
                    UpdateAxisOverview(_axisService.Axes.Select(item => item.Snapshot).ToArray());
                    UpdateSelectedAxisDetails();
                }
                return;
            }

            _refreshInProgress = true;
            var resultVersion = _resultVersion;
            try
            {
                var snapshots = await _axisService.ReadSnapshotAsync(_lifetimeCancellation.Token);
                if (IsDisposed || _lifetimeCancellation.IsCancellationRequested)
                {
                    return;
                }

                UpdateAxisOverview(snapshots);
                await RefreshJogSpeedLimitAsync();
                if (IsDisposed) return;
                UpdateConnectionState();
            }
            catch (OperationCanceledException)
            {
                // 页面关闭或切换时取消刷新属于正常生命周期。
            }
            catch (Exception ex)
            {
                if (IsDisposed)
                {
                    return;
                }
                var message = "刷新失败：" + ex.Message;
                if (CanUpdateCommandStatus(resultVersion) && helperLabel.Text != message)
                    ShowCommandResult(message);
                UpdateAxisOverview(Array.Empty<AxisSnapshot>());
                UpdateConnectionState();
            }
            finally
            {
                _refreshInProgress = false;
            }
        }

        // 更新四根轴的位置指示、状态文字和限位信号灯。
        private void UpdateAxisOverview(IReadOnlyList<AxisSnapshot> snapshots)
        {
            for (var index = 0; index < _positionIndicators.Length; index++)
            {
                var snapshot = index < snapshots.Count
                    ? snapshots[index].ForDisplay()
                    : new AxisSnapshot(index + 1);
                _positionIndicators[index].Update(
                    snapshot,
                    string.Empty,
                    _axisService.MinimumPosition,
                    _axisService.MaximumPosition,
                    _axisService.IsConnected);
                TrackJogFeedback(snapshot);
                _statusLabels[index].Text = GetAxisStatusText(snapshot);
                _statusLabels[index].ForeColor = GetStatusColor(snapshot);
                var connected = _axisService.IsConnected;
                UpdateSignalLamp(_negativeLimitLamps[index], "负限位",
                    connected && snapshot.NegativeLimitAvailable ? snapshot.NegativeLimit : null, UiPalette.Warning);
                UpdateSignalLamp(_originLamps[index], "原点",
                    connected ? snapshot.OriginSignal : null, UiPalette.Success);
                // 原点是传感器当前信号，已回原是 PLC 的标定状态，两者可以不同。
                bool hasFeedback = connected && snapshot.OriginSignal.HasValue;
                string enableText = snapshot.IsEnabled ? "已使能" : "未使能";
                if (!hasFeedback) enableText = "使能";
                UpdateSignalLamp(_enabledLamps[index], enableText,
                    hasFeedback ? snapshot.IsEnabled : null, UiPalette.Success);
                UpdateSignalLamp(_homedLamps[index], "已回原",
                    hasFeedback ? snapshot.IsHomed : null, UiPalette.Success);
                UpdateSignalLamp(_positiveLimitLamps[index], "正限位",
                    connected && snapshot.PositiveLimitAvailable ? snapshot.PositiveLimit : null, UiPalette.Warning);
            }
        }

        // 根据布尔信号更新一个状态灯的文字和颜色。
        // 只统计本次按下的轴，保留采样速度的正负号。界面采样值不等于 NC 真实峰值。
        private void TrackJogFeedback(AxisSnapshot snapshot)
        {
            if (!_jogActive || !_jogDirectionSent || _jogAxis?.AxisNumber != snapshot.AxisNumber)
                return;

            double speed = snapshot.Speed ?? 0;
            if (Math.Abs(speed) > Math.Abs(_jogPeakSpeed))
                _jogPeakSpeed = speed;

            if (_jogMotionSeen || (snapshot.IsMoving != true && speed == 0)) return;
            _jogMotionSeen = true;
            ShowCommandResult($"轴 {snapshot.AxisNumber} 已检测到运动，实际速度 {FormatValue(snapshot.Speed)}");
        }

        private static void UpdateSignalLamp(AntdUI.Label lamp, string caption, bool? active, Color activeColor)
        {
            // 无效、触发和未触发分别赋值，便于检查文字、颜色和实际信号。
            if (!active.HasValue)
            {
                lamp.Text = "○ " + caption + " --";
                lamp.BackColor = UiPalette.Canvas;
                lamp.ForeColor = UiPalette.Muted;
                lamp.AccessibleName = caption + "：无有效数据";
            }
            else if (active.Value)
            {
                lamp.Text = "● " + caption;
                lamp.BackColor = activeColor;
                lamp.ForeColor = Color.White;
                lamp.AccessibleName = caption + "：触发";
            }
            else
            {
                lamp.Text = "○ " + caption;
                lamp.BackColor = UiPalette.Canvas;
                lamp.ForeColor = UiPalette.SecondaryText;
                lamp.AccessibleName = caption + "：未触发";
            }
        }

        // 显示当前选中轴的状态、位置、速度和可用控制按钮。
        private void UpdateSelectedAxisDetails()
        {
            Axis axis = SelectedAxis;
            AxisSnapshot snapshot = axis.Snapshot.ForDisplay();
            // 轴状态旁显示 PLC 的点动限制。命令结果仍显示在页面下方。
            string status = GetAxisStatusText(snapshot);
            if (!string.IsNullOrEmpty(snapshot.JogBlockReason) && snapshot.JogBlockReason != status)
                status += $" · 点动受限（{snapshot.JogBlockReason}）";
            if (_jogStopStatus is not null)
                status = _jogStopStatus + " · " + status;
            selectedStatusLabel.Text = status;
            selectedStatusLabel.ForeColor = _jogStopStatus is null ? GetStatusColor(snapshot) : UiPalette.Warning;
            selectedActualLabel.Text = FormatValue(snapshot.ActualPosition);
            selectedSpeedLabel.Text = FormatValue(snapshot.Speed);
            selectedSpeedLabel.ForeColor = snapshot.Speed is > 0 or < 0 ? UiPalette.Success : UiPalette.SecondaryText;

            bool canControlAxis = axis.CanControl;
            bool canJog = CanJog(axis, snapshot);
            // 失去许可时主动走松手流程，避免按钮禁用后收不到 MouseUp。
            if (_jogActive && !canJog)
            {
                _ = StopActiveJogAsync();
            }
            // 主动停车在发出停止脉冲后单独清方向，等待确认时禁止新的点动。
            canJog = canJog && _stopRequestsInProgress == 0;
            SetCommandButtonEnabled(jogNegativeButton, canJog);
            SetCommandButtonEnabled(jogPositiveButton, canJog);
            SetCommandButtonEnabled(enableSelectedButton, canControlAxis);
            SetCommandButtonEnabled(disableSelectedButton, canControlAxis);
            SetCommandButtonEnabled(resetSelectedButton, canControlAxis);
            SetCommandButtonEnabled(homeSelectedButton, canControlAxis);
            SetCommandButtonEnabled(stopSelectedButton, canControlAxis);
        }

        // 按钮刷新和按下事件共用相同条件。清除方向的操作不受启动许可限制。
        private bool CanJog(Axis axis, AxisSnapshot snapshot)
        {
            return _jogSpeedLimit.HasValue && _jogStopStatus is null
                && string.IsNullOrWhiteSpace(_axisService.LastError)
                && axis.CanJog(snapshot, _jogActive && ReferenceEquals(_jogAxis, axis));
        }

        // 更新 ADS 连接文字、颜色和所有控制按钮状态。
        private void UpdateConnectionState()
        {
            if (!_axisService.IsConnected) InvalidateJogSpeedLimit();
            connectionStateLabel.Text = _axisService.ConnectionStateText;
            connectionStateLabel.ForeColor = _axisService.IsConnected && string.IsNullOrWhiteSpace(_axisService.LastError)
                ? UiPalette.Success
                : UiPalette.Danger;

            var canControlAll = _axisService.CanControlAll;
            SetCommandButtonEnabled(enableAllButton, canControlAll);
            SetCommandButtonEnabled(disableAllButton, canControlAll);
            SetCommandButtonEnabled(resetAlarmButton, canControlAll);
            SetCommandButtonEnabled(homeAllButton, canControlAll);
            SetCommandButtonEnabled(stopAllButton, canControlAll);
            UpdateSelectedAxisDetails();
        }

        // 按钮只跟随服务的操作许可；命令忙状态在事件入口检查，避免整排按钮闪动。
        private static void SetCommandButtonEnabled(AntdUI.Button button, bool canControl)
        {
            if (button.Enabled != canControl)
            {
                button.Enabled = canControl;
            }
        }

        // 切换轴选择后刷新所选轴的详细信息。
        private void AxisSelector_SelectedIndexChanged(object? sender, EventArgs e)
        {
            // 先清原轴方向，再禁用按钮等待读取所选轴上限。
            _ = StopActiveJogAsync();
            InvalidateJogSpeedLimit();
            UpdateSelectedAxisDetails();
            LoadHomeOffset();
        }

        private void LoadHomeOffset()
        {
            try
            {
                double home_offset = AppSettings.ReadAxisHomeOffset(SelectedAxis.AxisNumber);
                homeOffsetTextBox.Text = home_offset.ToString("G", CultureInfo.CurrentCulture);
            }
            catch (InvalidDataException ex)
            {
                homeOffsetTextBox.Clear();
                ShowCommandResult($"轴 {SelectedAxis.AxisNumber} 原点偏移读取失败：" + ex.Message);
            }
        }

        private void SaveHomeOffsetButton_Click(object? sender, EventArgs e)
        {
            int axis_number = SelectedAxis.AxisNumber;
            if (!double.TryParse(homeOffsetTextBox.Text, NumberStyles.Float,
                    CultureInfo.CurrentCulture, out double home_offset)
                || !double.IsFinite(home_offset))
            {
                ShowCommandResult($"轴 {axis_number} 请输入有限的原点偏移数值，单位跟随 NC 轴。");
                return;
            }

            try
            {
                // 保存只更新本站配置，偏移随下一次回原请求发送。
                AppSettings.SaveAxisHomeOffset(axis_number, home_offset);
                ShowCommandResult($"轴 {axis_number} 原点偏移已保存，下次模式 2 回原生效。");
            }
            catch (Exception ex)
            {
                AdsDiagnostics.RecordException("原点偏移保存", ex);
                ShowCommandResult($"轴 {axis_number} 原点偏移保存失败：" + ex.Message);
            }
        }

        // 切轴或断线后先清除旧上限，等该轴自己的 PLC 参数读回再允许点动。
        private void InvalidateJogSpeedLimit()
        {
            _jogLimitVersion++;
            _nextJogLimitRead = 0;
            _jogSpeedLimit = null;
            jogSpeedInput.Enabled = false;
            jogSpeedCaptionLabel.Text = "点动速度（等待上限）";
        }

        private async Task RefreshJogSpeedLimitAsync()
        {
            if (!_axisService.IsConnected || _jogActive || _stopRequestsInProgress > 0 ||
                Environment.TickCount64 < _nextJogLimitRead) return;

            // 普通轴反馈频繁刷新，速度上限每 5 秒更新一次；按下点动时服务会再次核对。
            _nextJogLimitRead = Environment.TickCount64 + 5000;
            int version = _jogLimitVersion;
            decimal? maximum = null;
            string caption;
            try
            {
                double limit = await _axisService.ReadJogSpeedLimitAsync(SelectedAxis.AxisNumber, _lifetimeCancellation.Token);
                if (limit >= 1 && double.IsFinite(limit))
                {
                    // 输入框保留一位小数，向下取到可输入的最大值。
                    decimal uiLimit = (decimal)Math.Min(limit, AxisService.ManualJogSpeedCeiling);
                    decimal rounded = decimal.Floor(uiLimit * 10M) / 10M;
                    maximum = (double)rounded <= limit ? rounded : rounded - 0.1M;
                }
                caption = maximum.HasValue ? $"点动速度（上限 {maximum:0.0}）" : "点动速度（上限低于 1）";
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                caption = "点动速度（上限读取失败）";
            }
            if (IsDisposed || version != _jogLimitVersion || !_axisService.IsConnected) return;
            _jogSpeedLimit = maximum;
            jogSpeedCaptionLabel.Text = caption;
            jogSpeedInput.Enabled = maximum.HasValue;
            if (maximum.HasValue)
            {
                jogSpeedInput.Maximum = maximum.Value;
                if (jogSpeedInput.Value > maximum.Value) jogSpeedInput.Value = maximum.Value;
            }
        }

        private async void EnableAllButton_Click(object? sender, EventArgs e)
        {
            const string OPERATION = "全部轴使能";
            if (!CanStartCommand(OPERATION)) return;

            long version = BeginCommand(enableAllButton, OPERATION);
            try
            {
                await _axisService.EnableAllAsync(_lifetimeCancellation.Token);
                await ReportSentAndRefreshAsync(version, OPERATION);
            }
            catch (Exception ex)
            {
                ReportCommandError(version, OPERATION, ex);
            }
            finally
            {
                EndCommand(enableAllButton);
            }
        }

        private async void DisableAllButton_Click(object? sender, EventArgs e)
        {
            const string OPERATION = "全部轴取消使能";
            if (!CanStartCommand(OPERATION)) return;

            long version = BeginCommand(disableAllButton, OPERATION);
            try
            {
                await _axisService.DisableAllAsync(_lifetimeCancellation.Token);
                await ReportSentAndRefreshAsync(version, OPERATION);
            }
            catch (Exception ex)
            {
                ReportCommandError(version, OPERATION, ex);
            }
            finally
            {
                EndCommand(disableAllButton);
            }
        }

        private async void ResetAlarmButton_Click(object? sender, EventArgs e)
        {
            const string OPERATION = "全部轴报警复位";
            if (!CanStartCommand(OPERATION)) return;

            long version = BeginCommand(resetAlarmButton, OPERATION);
            try
            {
                await _axisService.ResetAlarmsAsync(_lifetimeCancellation.Token);
                await ReportSentAndRefreshAsync(version, OPERATION);
            }
            catch (Exception ex)
            {
                ReportCommandError(version, OPERATION, ex);
            }
            finally
            {
                EndCommand(resetAlarmButton);
            }
        }

        private async void HomeAllButton_Click(object? sender, EventArgs e)
        {
            const string OPERATION = "全部轴回零";
            if (!CanStartCommand(OPERATION)) return;

            long version = BeginCommand(homeAllButton, OPERATION);
            try
            {
                // 命令受理后，按轴列表的顺序读取各轴已保存的偏移。
                var axes = _axisService.Axes;
                double[] home_offsets = new double[axes.Count];
                for (int i = 0; i < axes.Count; i++)
                {
                    home_offsets[i] = AppSettings.ReadAxisHomeOffset(axes[i].AxisNumber);
                }

                await _axisService.HomeAllAsync(home_offsets, _lifetimeCancellation.Token);
                await ReportSentAndRefreshAsync(version, OPERATION);
            }
            catch (Exception ex)
            {
                ReportCommandError(version, OPERATION, ex);
            }
            finally
            {
                EndCommand(homeAllButton);
            }
        }

        private async void ResetSelectedButton_Click(object? sender, EventArgs e)
        {
            Axis axis = SelectedAxis;
            string operation = $"轴 {axis.AxisNumber} 报警复位";
            if (!CanStartCommand(operation)) return;

            long version = BeginCommand(resetSelectedButton, operation);
            try
            {
                await axis.ResetAlarmAsync(_lifetimeCancellation.Token);
                await ReportSentAndRefreshAsync(version, operation);
            }
            catch (Exception ex)
            {
                ReportCommandError(version, operation, ex);
            }
            finally
            {
                EndCommand(resetSelectedButton);
            }
        }

        private async void HomeSelectedButton_Click(object? sender, EventArgs e)
        {
            Axis axis = SelectedAxis;
            string operation = $"轴 {axis.AxisNumber} 回零";
            if (!CanStartCommand(operation)) return;

            long version = BeginCommand(homeSelectedButton, operation);
            try
            {
                double home_offset = AppSettings.ReadAxisHomeOffset(axis.AxisNumber);
                await axis.HomeAsync(home_offset, _lifetimeCancellation.Token);
                await ReportSentAndRefreshAsync(version, operation);
            }
            catch (Exception ex)
            {
                ReportCommandError(version, operation, ex);
            }
            finally
            {
                EndCommand(homeSelectedButton);
            }
        }

        private async void EnableSelectedButton_Click(object? sender, EventArgs e)
        {
            await SetSelectedAxisEnabledAsync(enabled: true);
        }

        private async void DisableSelectedButton_Click(object? sender, EventArgs e)
        {
            await SetSelectedAxisEnabledAsync(enabled: false);
        }

        private async Task SetSelectedAxisEnabledAsync(bool enabled)
        {
            // 固定点击时的轴，等待期间切换选轴不影响本次命令和反馈。
            Axis axis = SelectedAxis;
            string operation = enabled ? $"轴 {axis.AxisNumber} 使能" : $"轴 {axis.AxisNumber} 撤使能";
            if (!CanStartCommand(operation)) return;

            // 同轴同方向的请求不重发。反向操作只取消上次反馈等待。
            int index = axis.AxisNumber - 1;
            var pending = _pendingEnableFeedback[index];
            if (pending is not null && !pending.IsCancellationRequested && _expectedEnabled[index] == enabled)
            {
                return;
            }
            pending?.Cancel();

            var button = enabled ? enableSelectedButton : disableSelectedButton;
            long version = BeginCommand(button, operation);
            try
            {
                if (enabled)
                {
                    await axis.EnableAsync(_lifetimeCancellation.Token);
                }
                else
                {
                    await axis.DisableAsync(_lifetimeCancellation.Token);
                }
            }
            catch (Exception ex)
            {
                ReportCommandError(version, operation, ex);
                return;
            }
            finally
            {
                EndCommand(button);
            }

            // 先释放命令入口，再等 PLC 确认，允许其他轴操作或本轴反向请求。
            if (IsDisposed) return;
            await ConfirmEnableAsync(axis.AxisNumber, enabled, operation, version);
            if (CanUpdateCommandStatus(version)) await RefreshValuesAsync();
        }

        private async void StopAllButton_Click(object? sender, EventArgs e)
        {
            await RunStopCommandAsync(null);
        }

        private async void StopSelectedButton_Click(object? sender, EventArgs e)
        {
            await RunStopCommandAsync(SelectedAxis);
        }

        // 按下负向点动按钮时启动负向点动。
        private async void JogNegativeButton_MouseDown(object? sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            await StartJogAsync(positive: false);
        }

        // 按下正向点动按钮时启动正向点动。
        private async void JogPositiveButton_MouseDown(object? sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            await StartJogAsync(positive: true);
        }

        // 松开点动按钮时立即停止当前点动。
        private async void JogButton_MouseUp(object? sender, EventArgs e)
        {
            await StopActiveJogAsync();
        }

        // 写入点动速度和方向启动信号。
        private async Task StartJogAsync(bool positive)
        {
            // 原轴未确认停稳前，即使已经松开按钮，也不能开始下一次点动。
            bool has_pending_jog = _jogAxis is not null;
            bool is_command_busy = _commandInProgress || _stopRequestsInProgress > 0;
            if (has_pending_jog || is_command_busy || IsDisposed || !_jogSpeedLimit.HasValue)
            {
                return;
            }

            // 保存按下时的轴对象，后续切换选择框也只清零这根轴。
            Axis axis = SelectedAxis;
            var feedback = axis.Snapshot.ForDisplay();
            if (!CanJog(axis, feedback) || !feedback.ActualPosition.HasValue) return;

            using var request = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeCancellation.Token);
            _pendingJogStart = request;
            _jogAxis = axis;
            _jogPositive = positive;
            _jogActive = true;
            _jogStartFailed = false;
            _jogDirectionSent = false;
            _jogMotionSeen = false;
            _jogPeakSpeed = 0;
            _jogStartPosition = feedback.ActualPosition.Value;
            long resultVersion = ++_resultVersion;
            OperationJournal.Record("手动控制",
                $"请求轴 {axis.AxisNumber} {(positive ? "正向" : "负向")}点动，速度 {jogSpeedInput.Value:0.0}");
            try
            {
                await axis.JogAsync(
                    positive,
                    true,
                    decimal.ToDouble(jogSpeedInput.Value),
                    request.Token);
                if (request.IsCancellationRequested) return;
                _jogDirectionSent = true;
                ReportCommandResult(resultVersion,
                    $"轴 {axis.AxisNumber} {(positive ? "正向" : "负向")}点动请求已发送，等待运动反馈");
            }
            catch (OperationCanceledException)
            {
                // 松手取消的结果由清方向流程统一记录。其他取消不能假定方向已清除。
                if (!request.IsCancellationRequested)
                    ReportCommandResult(resultVersion, $"轴 {axis.AxisNumber} 点动启动已取消，执行结果未确认");
            }
            catch (Exception ex)
            {
                if (request.IsCancellationRequested)
                {
                    OperationJournal.Record("手动控制", $"轴 {axis.AxisNumber} 点动释放后收到启动异常：" + ex.Message);
                }
                else
                {
                    _jogStartFailed = true;
                    _nextJogLimitRead = 0;
                    ReportCommandResult(resultVersion, $"轴 {axis.AxisNumber} 点动失败：" + ex.Message);
                }
            }
            finally
            {
                if (ReferenceEquals(_pendingJogStart, request)) _pendingJogStart = null;
            }
        }

        // 松手、移出按钮、切轴和切页往往相邻，只提交一次方向清除。
        private Task StopActiveJogAsync()
        {
            if (_jogActive)
            {
                return ConfirmJogStopAsync();
            }

            return _jogStopTask;
        }

        // 退出时先处理仍按住或未确认的点动，再释放手动 ADS 客户端。
        internal Task FinishJogOnCloseAsync()
        {
            _refreshTimer.Stop();
            return ConfirmJogStopAsync();
        }

        private Task ConfirmJogStopAsync()
        {
            if (IsDisposed || _jogAxis is null || !_jogStopTask.IsCompleted)
                return _jogStopTask;

            _jogStopTask = ConfirmJogStopCoreAsync(_jogAxis);
            return _jogStopTask;
        }

        // 在确认前一直保留原轴和方向，失败时单轴停止或全停可再次清除同一方向。
        private async Task ConfirmJogStopCoreAsync(Axis axis)
        {
            bool positive = _jogPositive;
            bool startFailed = _jogStartFailed;
            long resultVersion = _resultVersion;
            bool releasedEarly = !_jogDirectionSent && !startFailed;
            _pendingJogStart?.Cancel();
            _jogActive = false;
            string direction = positive ? "正向" : "负向";
            _jogStopStatus = $"轴 {axis.AxisNumber} 正在清除{direction}点动方向";
            OperationJournal.Record("手动控制", _jogStopStatus);
            UpdateSelectedAxisDetails();
            string result;
            try
            {
                var token = _lifetimeCancellation.Token;
                await axis.JogAsync(positive, false, 0, token);
                if (!IsDisposed)
                {
                    _jogStopStatus = $"轴 {axis.AxisNumber} 等待 PLC 确认停稳";
                    UpdateSelectedAxisDetails();
                }
                double? position = await _axisService.WaitForJogStoppedAsync(axis.AxisNumber, positive, token);
                _jogAxis = null;
                _jogStopStatus = null;
                // 未采到速度不能推断没有运动。短点动还可以比较按下和停稳时的反馈位置。
                string detail = DescribeJogFeedback(position);
                if (releasedEarly) detail = "启动确认前已释放，" + detail;
                if (startFailed) detail = "启动失败，" + detail;
                string summary = $"轴 {axis.AxisNumber} {direction}点动，{detail}";
                if (!IsDisposed) lastJogLabel.Text = "最近点动：" + summary;
                result = $"{summary}，方向已清除，PLC 已确认停稳";
            }
            catch (Exception ex)
            {
                // 写入失败或等待超时后仍锁住点动，日志保留 ADS 原因。
                _jogStopStatus = $"轴 {axis.AxisNumber} 停稳未确认（可点该轴停止或全停重试）";
                result = _jogStopStatus + "：" + AdsDiagnostics.DescribeException(ex);
            }

            if (!IsDisposed) UpdateSelectedAxisDetails();
            // 确认成功不覆盖点动启动失败的原始原因，也不盖掉后来发出的显式停止结果。
            bool can_update_status = CanUpdateCommandStatus(resultVersion) && _stopRequestsInProgress == 0;
            bool should_keep_start_error = startFailed && _jogStopStatus is null;
            if (can_update_status && !should_keep_start_error)
            {
                helperLabel.Text = _jogStopStatus is null
                    ? $"轴 {axis.AxisNumber} {direction}点动方向已清除，PLC 已确认停稳"
                    : result;
            }
            OperationJournal.Record("手动控制", result);
        }

        private string DescribeJogFeedback(double? position)
        {
            string detail = _jogMotionSeen ? "已采到运动反馈" : "未采到运动反馈";
            if (position.HasValue && position.Value != _jogStartPosition)
                detail = $"位置变化 {position.Value - _jogStartPosition:+0.######;-0.######;0}";
            if (_jogPeakSpeed != 0)
                detail += $"，采样峰速 {_jogPeakSpeed:+0.###;-0.###;0}";
            return detail;
        }

        // 仅普通命令检查忙状态，停止按钮始终走独立入口。
        private bool CanStartCommand(string operation)
        {
            if (IsDisposed) return false;
            if (_commandInProgress || _stopRequestsInProgress > 0)
            {
                OperationJournal.Record("手动控制", operation + "未发送，其他命令正在处理");
                return false;
            }
            return true;
        }

        private long BeginCommand(AntdUI.Button button, string operation)
        {
            // 全部轴使能或撤使能会取代之前各轴的反馈等待。
            if (button == enableAllButton || button == disableAllButton)
            {
                foreach (var pending in _pendingEnableFeedback) pending?.Cancel();
            }

            _commandInProgress = true;
            long version = ++_resultVersion;
            button.Loading = true;
            UpdateConnectionState();
            OperationJournal.Record("手动控制", "请求" + operation);
            return version;
        }

        private void EndCommand(AntdUI.Button button)
        {
            _commandInProgress = false;
            if (IsDisposed) return;

            button.Loading = false;
            UpdateConnectionState();
        }

        // ADS 写入成功只表示请求已提交，实际动作以 PLC 反馈为准。
        private async Task ReportSentAndRefreshAsync(long version, string operation)
        {
            ReportCommandResult(version, operation + "请求已发送，请查看实际反馈");
            if (CanUpdateCommandStatus(version)) await RefreshValuesAsync();
        }

        private void ReportCommandError(long version, string operation, Exception ex)
        {
            if (ex is OperationCanceledException)
            {
                ReportCommandResult(version, operation + "已取消，执行结果未确认");
                return;
            }

            AdsDiagnostics.RecordException("手动命令", ex);
            ReportCommandResult(version, operation + "操作失败：" + ex.Message);
        }

        private async Task ConfirmEnableAsync(int axisNumber, bool enabled, string operation, long version)
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeCancellation.Token);
            int index = axisNumber - 1;
            _pendingEnableFeedback[index] = wait;
            _expectedEnabled[index] = enabled;
            ReportCommandResult(version, operation + "请求已发送，等待 PLC 反馈");
            try
            {
                await _axisService.WaitForEnabledFeedbackAsync(axisNumber, enabled, wait.Token);
                wait.Token.ThrowIfCancellationRequested();
                ReportCommandResult(version, "PLC 已确认" + operation);
            }
            catch (OperationCanceledException) when (wait.IsCancellationRequested)
            {
                OperationJournal.Record("手动控制", operation + "反馈等待已取消，结果未确认");
            }
            catch (Exception ex)
            {
                AdsDiagnostics.RecordException(operation + "反馈", ex);
                ReportCommandResult(version, operation + "未确认：" + AdsDiagnostics.DescribeException(ex));
            }
            finally
            {
                if (ReferenceEquals(_pendingEnableFeedback[index], wait)) _pendingEnableFeedback[index] = null;
            }
        }

        // 停止不受普通命令忙状态拦截；每次请求均交给轴服务排队，允许选轴停止后追加全停。
        private async Task RunStopCommandAsync(Axis? axis)
        {
            if (IsDisposed)
            {
                return;
            }

            _stopRequestsInProgress++;
            bool stopsJog = _jogAxis is not null && (axis is null || ReferenceEquals(_jogAxis, axis));
            if (stopsJog) _pendingJogStart?.Cancel();
            // 让旧任务只写日志，不能覆盖新的停止结果。
            _resultVersion++;
            long resultVersion = _resultVersion;
            UpdateConnectionState();
            string target = axis is null ? "全部轴" : $"轴 {axis.AxisNumber} ";
            ShowCommandResult($"已请求{target}停止，正在发送命令……");
            bool commandSent = false;
            try
            {
                var token = _lifetimeCancellation.Token;
                Task request;
                if (axis is null)
                {
                    request = _axisService.StopAllAsync(token);
                }
                else
                {
                    request = axis.StopAsync(token);
                }

                // 停车优先发出，不等点动清方向。两项反馈都要检查，不能互相替代。
                Task jogStop = stopsJog ? ConfirmJogStopAsync() : Task.CompletedTask;
                await request;
                commandSent = true;
                ReportCommandResult(resultVersion, $"{target}停止命令已发送，等待 PLC 确认停稳");
                await _axisService.WaitForStopFeedbackAsync(axis?.AxisNumber, token);
                await jogStop;
                string result = stopsJog && _jogStopStatus is not null
                    ? $"{target}已停稳，点动清除未确认，请检查操作日志"
                    : $"PLC 已确认{target}停稳";
                ReportCommandResult(resultVersion, result);
            }
            catch (OperationCanceledException)
            {
                ReportCommandResult(resultVersion, $"{target}停车操作已取消，停稳未确认");
            }
            catch (Exception ex)
            {
                AdsDiagnostics.RecordException("手动停止", ex);
                string stage = commandSent ? "停稳未确认" : "停止命令发送失败";
                ReportCommandResult(resultVersion, $"{target}{stage}：{ex.Message}");
            }
            finally
            {
                _stopRequestsInProgress--;
                if (!IsDisposed)
                {
                    UpdateConnectionState();
                }
            }

            if (commandSent && CanUpdateCommandStatus(resultVersion))
            {
                await RefreshValuesAsync();
            }
        }

        // 结果明确记录一次，不再由主窗体监听标签文字变化来推断。
        // 较早的命令迟到时只留日志，不能覆盖更新的停车提示。
        private void ReportCommandResult(long version, string message)
        {
            if (CanUpdateCommandStatus(version))
                ShowCommandResult(message);
            else
                OperationJournal.Record("手动控制", message);
        }

        private void ShowCommandResult(string message)
        {
            helperLabel.Text = message;
            OperationJournal.Record("手动控制", message);
        }

        // 停止请求之后完成的旧命令、点动或刷新，不能覆盖最新停止提示。
        private bool CanUpdateCommandStatus(long resultVersion) =>
            !IsDisposed && resultVersion == _resultVersion;

        // 下拉框只负责选择对象，单轴命令不再反复传入轴号。
        private Axis SelectedAxis
        {
            get
            {
                int axisNumber = Math.Max(0, axisSelector.SelectedIndex) + 1;
                return _axisService.GetAxis(axisNumber);
            }
        }

        // 手动页不附加单位文字；没有有效反馈时仍显示“--”。
        private static string FormatValue(double? value) =>
            value.HasValue ? $"{value.Value:0.00}" : "--";

        // PLC 没有提供运动位时保留原反馈，报警与限位优先显示。
        private static string GetAxisStatusText(AxisSnapshot snapshot)
        {
            if (snapshot.HasAlarm || snapshot.PositiveLimit || snapshot.NegativeLimit)
                return snapshot.StatusText;
            if (snapshot.IsMoving == true)
                return "运动中";
            if (snapshot.IsMoving == false && snapshot.StatusText == "就绪")
                return "静止";
            return snapshot.StatusText;
        }

        // 根据报警、限位和运行状态选择状态文字颜色。
        private static Color GetStatusColor(AxisSnapshot snapshot)
        {
            if (snapshot.HasAlarm)
            {
                return UiPalette.Danger;
            }
            if (snapshot.PositiveLimit || snapshot.NegativeLimit)
            {
                return UiPalette.Warning;
            }
            if (snapshot.IsMoving == true || snapshot.StatusText == "就绪" || snapshot.StatusText == "运行中")
            {
                return UiPalette.Success;
            }
            return UiPalette.Muted;
        }

        // 页面释放时停止定时器、取消任务并按需释放轴服务。
        private void Manual_Disposed(object? sender, EventArgs e)
        {
            // Designer 或父窗体重复 Dispose 时，不能再次取消已释放的任务对象。
            Disposed -= Manual_Disposed;
            _refreshTimer.Stop();
            _refreshTimer.Dispose();
            _lifetimeCancellation.Cancel();
            _lifetimeCancellation.Dispose();
            if (_ownsAxisService)
            {
                _axisService.Dispose();
            }
        }
    }
}
