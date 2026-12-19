using System.ComponentModel;

namespace Page_switching
{
    // 保持可继承的 partial UserControl，供 WinForms Designer 创建设计实例。
    public partial class ControlAuthority : UserControl
    {
        // 与自动页相同：设计器设置 Site 后也应跳过运行时布局调整。
        private bool IsDesignSurface => LicenseManager.UsageMode == LicenseUsageMode.Designtime
            || DesignMode || Site?.DesignMode == true;

        private readonly AxisService? _axisService;
        private readonly CancellationTokenSource _requestsCancellation = new();
        private bool _requestPending;

        public ControlAuthority() : this(null) { }

        public ControlAuthority(AxisService? axisService)
        {
            _axisService = axisService;
            InitializeComponent();
            // 设计模式只创建静态控件，不调用运行时快照格式化逻辑。
            if (IsDesignSurface) return;
            ApplyMonitorSnapshot(new MachineMonitorSnapshot());
            // 主窗体和控件可能重复释放；统一走可重复调用的取消入口。
            Disposed += ControlAuthority_Disposed;
        }

        // 清理入口具名，便于检查取消和释放的先后顺序；共享轴服务由主窗体释放。
        private void ControlAuthority_Disposed(object? sender, EventArgs e)
        {
            CancelRequests();
            _requestsCancellation.Dispose();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            if (IsDesignSurface)
            {
                base.OnLayout(e);
                return;
            }
            // 同步已随 DPI 缩放的最小画布，小窗口可滚动到全部规则和按钮。
            if (pagePanel != null && AutoScrollMinSize != pagePanel.MinimumSize)
                AutoScrollMinSize = pagePanel.MinimumSize;
            base.OnLayout(e);
        }

        internal void ApplyMonitorSnapshot(MachineMonitorSnapshot snapshot)
        {
            if (IsDisposed) return;

            _connectionValue.Text = snapshot.IsConnected ? "已连接" : "未连接";
            _connectionValue.ForeColor = snapshot.IsConnected ? UiPalette.Success : UiPalette.Warning;
            _stationValue.Text = _axisService?.ControlStationCode switch
            {
                1 => "造波控制室",
                2 => "拖车本地",
                3 => "远程操作室",
                _ => "未配置本站身份（保存后重启生效）"
            };
            // 新配套 PLC 明确定义 1 中心、2 本地、3 远程，反馈是实际仲裁结果。
            _ownerValue.Text = Auto.FormatMonitorField(snapshot.ControlOwner, Auto.FormatControlOwner);
            _stateValue.Text = Auto.FormatMonitorField(snapshot.ControlMode, Auto.FormatControlMode);
            _safetyValue.Text = snapshot.QualityText;
            _safetyValue.ForeColor = snapshot.IsLive ? UiPalette.Success : UiPalette.Warning;
            _watchdogValue.Text = snapshot.IsLive
                ? snapshot.Heartbeat.ToDisplayText()
                : "--（" + snapshot.QualityText + "）";

            ApplyAuthorityStatus();
        }

        // 提示与按钮始终使用同一份当前授权反馈，历史操作结果只写入日志。
        private void ApplyAuthorityStatus()
        {
            // 顶部监控和操作按钮来自不同的 ADS 连接。交接只看控制连接的授权反馈。
            var authority = _axisService?.AuthorityStatus;
            bool is_connected = _axisService?.IsConnected == true;
            bool has_station = _axisService is not null && _axisService.ControlStationCode != 0;
            bool has_valid_feedback = is_connected && has_station && authority?.IsFresh == true;
            bool is_locked = authority?.Locked != false;
            bool is_owner = authority?.Granted == true && authority.Owner == _axisService?.ControlStationCode;

            // 同一次只能申请或释放，等待应答时两个按钮都不允许重复点击。
            bool can_change = has_valid_feedback && !is_locked && !_requestPending;
            _requestButton.Enabled = can_change && !is_owner;
            _releaseButton.Enabled = can_change && is_owner;

            if (_axisService is null)
            {
                return;
            }

            if (!has_station)
            {
                _safetyValue.Text = "请配置本站身份并重启；本站身份不等于 PLC 已授权";
                _safetyValue.ForeColor = UiPalette.Warning;
                return;
            }

            if (!has_valid_feedback || authority is null)
            {
                _safetyValue.Text = !is_connected ? "控制 ADS 未连接"
                    : authority?.Error ?? "控制权反馈已过期，等待 PLC 最新反馈";
                _safetyValue.ForeColor = UiPalette.Warning;
                return;
            }

            _ownerValue.Text = Auto.FormatControlOwner(authority.Owner);
            if (is_locked)
            {
                _safetyValue.Text = "忙碌中，暂不能交接";
            }
            else if (is_owner)
            {
                _safetyValue.Text = "本站已授权，可释放";
            }
            else if (authority.Owner == 0)
            {
                _safetyValue.Text = "未分配，可申请";
            }
            else
            {
                _safetyValue.Text = "可按站点优先级申请";
            }

            // I/O 无效只追加提示，交接锁和运动许可仍由 PLC 分别判断。
            if (authority.FeedbackInvalid)
            {
                _safetyValue.Text += "；I/O 无效，禁止运动";
            }
            bool show_success = is_owner && !is_locked && !authority.FeedbackInvalid;
            _safetyValue.ForeColor = show_success ? UiPalette.Success : UiPalette.Warning;
        }

        private async void RequestButton_Click(object? sender, EventArgs e)
        {
            await ChangeAuthorityAsync(release: false);
        }

        private async void ReleaseButton_Click(object? sender, EventArgs e)
        {
            await ChangeAuthorityAsync(release: true);
        }

        // 服务等待同序号的 PLC 应答，页面不自行修改控制端。
        private async Task ChangeAuthorityAsync(bool release)
        {
            if (_axisService is null || _requestPending) return;
            _requestPending = true;
            _requestButton.Enabled = false;
            _releaseButton.Enabled = false;
            try
            {
                await _axisService.ChangeControlAuthorityAsync(release, _requestsCancellation.Token);
                OperationJournal.Record("控制权", release ? "PLC 已确认释放控制权" : "PLC 已确认本站取得控制权");
            }
            catch (OperationCanceledException) when (_requestsCancellation.IsCancellationRequested)
            {
                // 关闭窗口只取消等待，已经交给 PLC 的请求不能自动重发。
                return;
            }
            catch (Exception ex)
            {
                OperationJournal.Record("控制权", "操作未成功：" + ex.Message);
            }
            finally
            {
                _requestPending = false;
                if (!IsDisposed && !Disposing)
                {
                    ApplyAuthorityStatus();
                    RefreshRequested?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        internal void CancelRequests()
        {
            // 主窗体和控件 Dispose 都可能进入清理，已取消后不再访问已释放的源。
            if (!_requestsCancellation.IsCancellationRequested) _requestsCancellation.Cancel();
        }

        private void RefreshButton_Click(object? sender, EventArgs e)
        {
            if (LicenseManager.UsageMode == LicenseUsageMode.Designtime) return;

            // 刷新不要求持有控制权，由主窗体发起监控读取。
            RefreshRequested?.Invoke(this, EventArgs.Empty);
        }

        internal event EventHandler? RefreshRequested;
    }
}
