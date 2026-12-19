namespace Page_switching;

// 同一 AxisService 的统计挂接入口；统计服务使用独立只读采样，不另建运动控制服务。
public sealed partial class AxisService
{
    private AxisRuntimeMonitoringService? _runtimeMonitoring;

    // 页面只取最近一次统计快照。尚未启动监测时返回 null。
    internal AxisMonitoringReport? RuntimeMonitoringReport => _runtimeMonitoring?.Latest;

    private void StartRuntimeMonitoring(uint sequence, uint heartbeat)
    {
        try
        {
            // 首次运行时创建，后续复用已有服务。每次用本轮轨迹序号、本站编号和起始心跳开始统计。
            if (_runtimeMonitoring is null)
            {
                _runtimeMonitoring = new AxisRuntimeMonitoringService(_options);
            }

            _runtimeMonitoring.Start(sequence, ControlStationCode, heartbeat);
        }
        catch (Exception ex)
        {
            // 监测和日志都属于辅助功能，任一失败都不能中断原有运动流程。
            try
            {
                OperationJournal.Record("运行超限统计", "统计准备失败，不改变运动流程：" + ex.Message);
            }
            catch (Exception log_error)
            {
                System.Diagnostics.Debug.WriteLine(log_error);
            }
        }
    }

    // 本轮结束时通知后台收尾。运动线程无需等待最后一次采样或文件写入。
    private void EndRuntimeMonitoring(string reason)
    {
        try
        {
            _runtimeMonitoring?.Complete(reason);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("统计结束失败：" + ex);
        }
    }

    // 软件退出时由主窗体等待 StopAsync，取消采样和等待超时由监测服务统一处理。
    internal Task ShutdownRuntimeMonitoringAsync()
    {
        if (_runtimeMonitoring is null)
        {
            return Task.CompletedTask;
        }

        return _runtimeMonitoring.StopAsync();
    }
}
