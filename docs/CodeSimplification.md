# 调试入口与代码取舍

[文档导航](README.md) · [上位机功能分工](上位机功能分工.md)

从能复现问题的页面事件或 PLC 扫描环节进入。先核对数据来源，再跟一次完整的读、写或发布过程。

## 第一次看项目，先跟一条点动命令

1. 从 [Program.Main](../Program.cs) 进入。[AppSettings.Initialize](../Infrastructure/AppSettings.cs)
   读取运行程序旁的 [appsettings.json](../appsettings.json)。先核对实际启动的 EXE 所在目录。
   `LoginEnabled` 决定是否显示登录框。主窗体启动服务的入口是
   [StartServicesAsync](../Forms/main_page.cs)。
2. 打开[手动页](../panel/manual.cs)，查找 `JogPositiveButton_MouseDown`。
   `StartJogAsync` 保存本次点动的轴。选中轴 2 时，顺着
   [Axis.JogAsync](../Axis/ManualControl/Axis.cs) 进入
   [AxisService.JogAsync](../Axis/ManualControl/AxisService.Manual.cs)，核对轴号、方向、速度。
3. 查看 `ControlStationCode` 和 `AdsAxis2JogPositiveCommand`。按仓库默认地址，若站号为 1，
   `{station}` 展开后是 `GVL_control.aStation[1].aAxis[2].jogz`。
   在 [WriteAdsValueAsync](../Axis/AxisService.cs) 看 `symbol`、`type` 和 `value`。
   先核对 `lrJogSpeed`，再核对正向位是否写入 `TRUE`。现场改过地址时以实际 `symbol` 为准。
4. 在 [MAIN](../PLC/TwinCAT_NB/axis_4/POUs/MAIN.TcPOU) 顺着一个扫描周期往下读。

   `A01 读取轴状态 → A02 仲裁控制权 → fbAxisConfig 更新参数 → A03 接收手动命令`
   `→ A04 轨迹联锁 → A05 执行四轴手动命令 → A06 发布反馈`

   命令已写入但轴不动，先核对授权站和轴号，再看 `fbPower.Status`。
   仓库版可看 `Data.nJogBlockReason`。桌面独立版没有这个字段，检查 `xManual` 和 `xPermit`。
   对照 `GVL_axis.Axis2` 的 `xEnabled`、`xBusy`、`udiErrorId` 和上位机反馈快照。
5. 松开按钮后跟 `JogButton_MouseUp → StopActiveJogAsync → ConfirmJogStopCoreAsync`。
   检查原先的 `_jogAxis`、方向位清除及停稳反馈。中途切换选中轴时仍要跟踪原轴。

断点演练请在离线环境进行。暂停上位机可能中断心跳，现场运行时用日志和在线监视核对。

| 手动页入口 | 接下来查找 | PLC 命令 |
| --- | --- | --- |
| `EnableAllButton_Click` | `EnableAllAsync → SetAllEnabledAsync → WriteAllAsync` | `xStart` |
| `StopSelectedButton_Click` | `Axis.StopAsync → StopAxisAsync` | `xStop` |
| `HomeSelectedButton_Click` | `Axis.HomeAsync → HomeAxisAsync` | `gohome` 或 `xHomeWithOffset` 和 `lrHomeOffset` |
| `HomeAllWithOffsetsAsync` | 分别读轴 1 至 4 的偏移，再进 `HomeAllAsync` | 逐轴核对偏移与请求 |

## 回原卡在哪一步

在 [FB_AxisConfig](../PLC/TwinCAT_NB/axis_4/POUs/AxisConfig_轴配置/FB_AxisConfig.TcPOU)
查找 `aConfig[2]` 看轴 2 的寻原参数。进入 `ApplyAxisConfig` 看共用行程、速度、加速度、
停止减速度、首点速度和容差。原点偏移在手动页按轴保存。
模式一仓库使用 `MC_DefaultHoming`，桌面独立版保留 `MC_Direct`。

模式二打开 [FB_SensorHome](../PLC/TwinCAT_NB/axis_4/POUs/ManualControl_手动控制/FB_SensorHome.TcPOU)
的 `CASE state OF`，监视 `MAIN.fbAxis2.sensor_home` 下的 `state` 和 `error_id`。

| 步骤 | 等待什么 |
| --- | --- |
| 0 → 10 | 收到请求，检查许可和参数，清除旧回原标志 |
| 20 → 30 | 反向越过原点开关或到达本侧限位，停稳并检查换向许可 |
| 40 → 50 | 沿固定方向触发开关，等待轴停稳 |
| 60 | 将停稳位置设零，偏移为零时结束 |
| 70 → 75 → 80 | 移至有符号的偏移位置，到位且停稳后再次设零 |
| 90 | 中止停车，记录错误并查[回原故障码](../PLC/TwinCAT_NB/FOUR_AXIS_CONTROL.md) |

回到步骤 0 只表示空闲。还要核对 `GVL_axis.Axis2.xHomed` 和错误状态。

## 从 CSV 跟到 PLC 数据就绪

先看[文件导入](../panel/auto.Wave.cs)的 `WaveTrajectoryFile.Read`，再跟着
[自动页](../panel/auto.cs)的 `UploadWaveAsync` 进入上传流程。
在[点位上传](../Axis/PointUpload/AxisService.PointUpload.cs)找到 `UploadWaveCoreAsync`。

| 顺序 | 方法及检查点 |
| --- | --- |
| 1 | `ValidateAndArchiveAsync` 核对轴参数和点位，保存归档 |
| 2 | `ClearPreviousWaveAsync → WriteUploadHeaderAsync` 清旧数据，写点数和周期 |
| 3 | `SendWaveSegmentsAsync → WritePointBatchAsync` 看当前段、轴号、起点和本批长度 |
| 4 | `ConfirmSegmentAsync` 对照本段应答序号，末段只计算剩余有效点 |
| 5 | `AssembleWaveAsync` 请求拼表，确认 PLC 数据就绪 |

每轴最多 2,100,000 点，每段最多 100,000 点，共 21 段。每批最多 1,024 点。
`aUpload[段,轴,点]` 的段号和点号从 0 开始，轴号从 1 开始。
每点使用 `double / LREAL`，周期 2 ms。发送成功和轨迹启动是两个独立状态。

## 按现象找断点

| 现象 | 第一处断点 | 观察值 |
| --- | --- | --- |
| 上位机启动后连不上 PLC | [Mainpage.StartServicesAsync](../Forms/main_page.cs)、[AdsTcpRouterRuntime.StartAsync](../Infrastructure/AdsTcpRouterRuntime.cs) | 实际配置文件、运行端口、Router 模式、异常阶段 |
| 手动未连接，监控已恢复 | [AxisService.ConnectAtStartupAsync](../Axis/AxisService.cs)、[GetConnectedClient](../Axis/AxisService.cs) | 首次连接结果、实际客户端状态 |
| 手动页四轴反馈缺失 | [AxisService.ReadSnapshotAsync](../Axis/Feedback/AxisService.Feedback.cs) 的整帧读取 | PLC 符号、布局、底层异常、快照是否失效 |
| 机器监控等待或过期 | [MachineMonitorService.RefreshAsync](../Axis/Feedback/MachineMonitorService.cs) 的整帧读取、`LatestSnapshot` | 读取阶段、心跳是否变化、最近有效时间、质量 |
| 请求未得到控制权 | [AxisService.ChangeControlAuthorityAsync](../Axis/ControlAuthority/AxisService.Authority.cs)、[PLC 仲裁块](../PLC/TwinCAT_NB/axis_4/POUs/ControlAuthority_控制权/FB_ControlAuthority.TcPOU) | 站号、心跳、运行锁、请求及应答序号 |
| PLC 收到命令但轴未动作 | [MAIN.A03_ManualCommands](../PLC/TwinCAT_NB/axis_4/POUs/MAIN.TcPOU)、[FB_AxisControl](../PLC/TwinCAT_NB/axis_4/POUs/ManualControl_手动控制/FB_AxisControl.TcPOU) | 授权站号、该轴邮箱、实际使能、运动条件和 MC 错误 |
| 页面上看不到本扫描实际状态 | [FB_HmiFeedback](../PLC/TwinCAT_NB/axis_4/POUs/Feedback_反馈/FB_HmiFeedback.TcPOU) | 发布顺序、`stMonitor` 布局和四轴反馈 |
| 点位发送或停稳失败 | [点位下发入口](../Axis/PointUpload/AxisService.PointUpload.cs)、[停止入口](../Axis/Trajectory/AxisService.WaveStop.cs) | 参数版本、上传段和序号、实际停稳及退出结果 |
| 浪高仪已收到字节却没有样本 | [WaveHeightMeterClient](../Wave/Acquisition/WaveHeightMeterClient.cs)、[帧协议](../Wave/Acquisition/WaveHeightProtocol.cs) | 帧头、数据累计、帧长、CH1 原始计数 |
| 曲线、分析或文件有问题 | [采集工作区](../Wave/Acquisition/WaveDataWorkspace.cs)、[分析输入](../Wave/Analysis/WaveSeriesFile.cs) | 实际输入路径、单位、采样率、通道及标定版本 |

## 当前直接数据路径

- PLC 从授权站对应轴读取一份命令，在命令门中提取速度和方向。交接扫描执行清理，失联停车有单独输入。
- 上位机的手动和独立监控各在自己的刷新方法里直接调用 `ReadAnyAsync<PlcMachineMonitor>`。句柄由 DLL 管理，页面只消费转换后的反馈。
- 连接状态直接取自控制客户端。轴快照、运行会话、心跳和请求序号有各自生命周期，保留这些状态用于确认真正的设备反馈。

修改时优先用具名事件、清晰的 `if/else` 和普通循环。单次调用只搬运参数的方法可并回调用点。多处共用的权限、锁、异常和释放逻辑集中在现有入口。PLC 展开变量时保留扫描顺序、取值时刻和外部符号，轴动作与反馈通过现有离线测试核对。界面布局继续保存在 Designer。

通信现场诊断见 [ADS 连接与排查](AdsConnectionGuide.md)，PLC 现场验收见 [TwinCAT 对接](TwinCAT_NB_Integration.md)。
