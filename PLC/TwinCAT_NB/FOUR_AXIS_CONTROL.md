# 四轴基础控制与整条位置表执行

> **2026-12-21 模拟工程 B 基线**
> 统一入口为仓库根目录的 `Page switching.sln`，也可独立打开本目录的 `TwinCAT_NB.sln`。外部同名工程仅供备份。
> 本版 Task1、NC SAF 和 NC SVB 均为 2 ms。Task1 绑定 CPU 1，优先级 8。NC 绑定 CPU 0。四轴均为模拟模式，MAIN 固定给出运行许可，仅用于模拟调试。
> 普通回原使用 MC_Direct。模式二默认关闭，速度来自 ST_AxisConfig.lrHomeVelocity。基础监控帧仍为 164 字节。
> 下文为迁移前工程 A 的设计记录。任务、回原、控制接口和诊断差异以本版工程文件为准。

当前实现参考 `PLC-2M-20241113（60分钟）\PLC-2M-20241113（60分钟）\TwinCAT Project1\setpositionGen` 的位置表、首点定位及 2 ms 外部给定流程。参考工程未修改。PC 先读取四轴实际配置并预检整表，合格后才将四轴位置点的所有段下发到独立接收区，全部段确认后单独请求 PLC 统一拼接，完整表拼好后才允许启动。

## 手动页诊断

在工程 B 基线上追加独立符号 GVL_HMI.stManualDiagnostics，版本 1，共 24 字节。帧头 8 字节，依次为版本、长度和基础帧心跳。其后按轴号排列，每轴 4 字节，包含实际运动位、反馈有效位和点动阻止原因码。反馈无效时将运动位清为 FALSE，不能据此判断轴已停稳。

FB_AxisControl 最后调用 UpdateManualDiagnostics，只记录首个原因，0 表示没有提示。FB_HmiFeedback 在四轴执行完后发布。手动页核对版本、长度及心跳再合并。

在 TwinCAT RT (x64) 编译结果中，ST_AxisAds 由 56 字节增至 64 字节。原 20 个字段偏移不变，新增 xFeedbackValid 和 nJogBlockReason 的字节偏移分别为 56 和 58。整块读取该结构的外部工具需核对读取长度和数组步长。已部署的旧工程 B 仍只发布基础帧。

## PLC 程序划分

`PlcTask` 每 2 ms 调用一次 [MAIN](axis_4/POUs/MAIN.TcPOU)。`MAIN` 按准备、执行、发布三段组织扫描。找具体业务时，再进入 `POUs` 下对应的功能目录。

| 目录 | 程序 | 职责 |
| --- | --- | --- |
| 控制权 | [FB_ControlAuthority](axis_4/POUs/ControlAuthority_控制权/FB_ControlAuthority.TcPOU)、`F_ControlDecision` | 处理站点心跳、申请、释放和优先级，公布谁有控制权 |
| 轴配置 | [FB_AxisConfig](axis_4/POUs/AxisConfig_轴配置/FB_AxisConfig.TcPOU)、参数校验函数 | 空闲时设置虚拟轴参数。其他块统一读取 `GVL_motion.aConfig` |
| 手动控制 | [FB_AxisCommandGate](axis_4/POUs/ManualControl_手动控制/FB_AxisCommandGate.TcPOU)、[FB_AxisControl](axis_4/POUs/ManualControl_手动控制/FB_AxisControl.TcPOU) | 命令门负责取请求，单轴块负责执行使能、复位、点动、回原和停止 |
| 点位与轨迹 | [FB_FourAxisTrajectory](axis_4/POUs/Trajectory_点位与轨迹/FB_FourAxisTrajectory.TcPOU)、`F_TrajectoryPoint` | 管理现有点位接收、拼表及组执行 |
| 反馈 | [FB_HmiFeedback](axis_4/POUs/Feedback_反馈/FB_HmiFeedback.TcPOU) | 汇总四轴实际状态、故障和心跳，发布给上位机读取 |

在 XAE 中展开 `MAIN`，可以打开表中的 Action。轴配置由 `MAIN` 直接调用，位于控制权仲裁和手动命令分派之间。

| 扫描阶段 | 按执行顺序看 |
| --- | --- |
| 1. 准备 | `A01_ReadAxisStatus` 逐轴刷新 NC → `A02_ControlAuthority` 判断授权 → `fbAxisConfig()` 检查空闲并应用轴配置 |
| 2. 执行 | `A03_ManualCommands` 转交手动请求 → `A04_TrajectoryControl` 判断组占用与命令冲突 → `A05_ManualAxes` 调用四个独立的轴控制实例 |
| 3. 发布 | `A06_PublishFeedback` 把本扫描的执行结果发布到 `GVL_HMI.stMonitor` |

追一个手动动作时，顺着三个数据区看。请求在 `GVL_control.aStation[站号].aAxis[轴号]`，PLC 内部的轴命令和执行结果在 `GVL_axis.Axis1..Axis4`，上位机读取的状态在 `GVL_HMI.stMonitor`。例如使能请求经命令门到 `xStart`，实际使能结果取 `MC_Power.Status`，通过 `xEnabled` 发布。

在 `A05_ManualAxes` 的四个调用处可以直接看到三个公共输入的来源。`xMotionPermit` 取自 `GVL_motion.xMotionPermit`，`xCanCommand` 取自 `GVL_control.xCanCommand`，`xGroupBusy` 取自 `A04_TrajectoryControl` 本扫描更新的 `GVL_motion.xBusy`。

查参数时直接打开 `GVL_motion.aConfig[轴号]`。手动轴块和参数校验函数按只读引用使用这份配置。现有轨迹块在启动时锁存参数，便于让一次运行和停车使用同一套数值。

### 手动按键没反应时先看这里

在 TwinCAT 中只观察变量值。下表以「拖车本地站操作轴 1」为例，造波控制室看 `aStation[1]`，远程操作室看 `aStation[3]`。先找到第一处与预期不符的位置，再进入对应程序。

| 看哪里 | 怎样判断 |
| --- | --- |
| **1. 控制权** `GVL_control.nOwner`、`GVL_control.xCanCommand` | 应看到 `nOwner=2`、`xCanCommand=TRUE`。若不满足，先看 `GVL_control.aStation[2].xOnline` 和同序号的 `nResult`，确认是站点失联、交接锁定还是其他站持有。 |
| **2. 请求到没到** `GVL_control.aStation[2].aAxis[1]`、`GVL_axis.Axis1` | 对比同名请求。使能看 `xStart`，点动看 `jogz` / `jogf`，回原看 `gohome`。邮箱有值而轴区没有时，看 `MAIN.nManualStation` 是否等于 2。交接扫描中它为 0。 |
| **3. 轴为什么没执行** `MAIN.fbAxis1` | 使能先看输入 `xMotionPermit`、`xCanCommand` 和 `GVL_sy.axis[1].Status.IoDataInvalid`。使能后无法点动，先看 `xStopRequest`、`xConfigValid`、`xGroupBusy`。`xManual=TRUE` 后仍不点动，再看 `xJogArmed` 和 `xJogSpeedValid`，以及两方向是否同时按下。 |
| **4. 执行结果** `GVL_axis.Axis1` | `xEnabled` 是实际使能，`xMotorRun` 是实际运动，`xHomed` 是回原反馈。`xError=TRUE` 时记下 `udiErrorId`。若 PLC 反馈正确而软件显示不对，再查 `GVL_HMI.stMonitor.Axis1` 和监控心跳。 |

`xJogArmed` 在停车或轨迹占用后需要两方向按钮都松开才会重新允许点动。点动速度和轴参数可同时观察 `GVL_axis.Axis1.lrJogSpeed` 和 `GVL_motion.aConfig[1].lrMaxVelocity`。

### 两种手动回原

上位机继续用「选中轴回零」和「全部轴回零」。PLC 按 `GVL_motion.aSensorHome[轴号]` 选择各轴的回原方式。
初始 `is_enabled=FALSE`，模式 1 沿用配套工程的 NC 标准回原。

模式 2 使用 `axPositiveLimit`、`axNegativeLimit`、`axHomeSensor`，信号为 `TRUE` 表示触发。
确认实轴的输入映射、极性、限位方向和安全运行许可后，在每根轴的配置里填入这四项，再开启 `is_enabled`。

| 参数 | 用途 |
| --- | --- |
| `approach_direction` | 固定触边方向，`1` 正向、`-1` 负向 |
| `jog_speed` | 现场确认的寻原低速，不能超过该轴最大速度 |
| `max_travel` | 寻原往返与偏移定位的总行程上限，单位跟随 NC |
| `search_timeout` | 从接单到确认设零的总时限 |

该轴允许位置范围要包含 0。

`FB_SensorHome` 先清除旧回原标志，再向触边方向的反方向搜索。越过原点传感器或遇到该方向的限位时先停稳，
再沿固定方向进入原点传感器。朝行程内侧退回时，须确认该方向仍获驱动许可并释放停车锁才执行 `JOG`。
遇双限位、传感器冲突或反向阶段到达另一端时退出。触发原点开关后先停稳，将当前位置设为 0。

在上位机手动页选轴后填写「原点偏移」并保存。四轴偏移分别保存在本站 EXE 同目录的 `appsettings.json`，
键名为 `Axis1HomeOffset` 至 `Axis4HomeOffset`，单位跟随 NC。保存偏移本身只写 JSON。
模式 2 第一次设零后，偏移非零时用寻原低速移到偏移坐标，确认到位且停稳再把当前位置设为 0。
偏移为 0 时在第一次设零后结束。模式 1 使用原回原命令。

带偏移请求使用本站本轴的 `lrHomeOffset` 和 `xHomeWithOffset`，与普通 `gohome` 区分。
整次寻原和偏移定位共用 `max_travel` 与 `search_timeout`。偏移定位中止后，中间零点继续保持未完成状态，
需要重新成功回原才可启动自动造波。

排故时在 `MAIN.fbAxis1.sensor_home` 到 `MAIN.fbAxis4.sensor_home` 看 `state` 和 `error_id`。
`F101` 参数未就绪，`F102` 轴未就绪，`F103` 信号冲突，`F104` 超时，`F105` 超出总行程，
`F106` 方向被限制，`F107` NC 校准失败，`F108` 中止，`F109` 偏移或到位反馈无效。
寻原未退出时本轴保持占用，控制权交接和轨迹启动须等退出。

收段、拼表与轨迹执行仍在 `FB_FourAxisTrajectory` 内。整表数值预检已迁移到上位机 `WavePointValidator.Validate`；PLC 状态 10 仅检查配置和轴就绪，`F_TrajectoryPoint` 用于运行送点。

## 上位机功能入口与读写方向

| 操作 | 上位机入口 | PLC 处理位置 |
| --- | --- | --- |
| 查看状态 | 读取 `GVL_HMI.stMonitor`；完整故障和轨迹诊断读取 GVL_HMI 对应字段 | A01 刷新，A06 发布；不要求持有控制权 |
| 申请、释放控制权 | 写本站 `GVL_control.aStation[站号]` 的请求与心跳；读取同序号应答和授权结果 | A02 控制权仲裁 |
| 手动操作 | 写本站 `GVL_control.aStation[站号].aAxis[轴号]` | A03 转交已授权命令，A05 执行基础轴控制 |
| 下发点位 | 写 `GVL_motion.aUpload`、元数据和上传握手请求 | A04 调用现有轨迹块登记、拼表；下发完成不会自动启动 |
| 启动、停止轨迹 | 写 GVL_motion 中的站号、启动/停止命令与运行心跳 | A04 执行原有授权和运行条件检查 |

`GVL_axis.Axis1..Axis4` 是 PLC 内部命令及反馈：命令由命令门转交，实际反馈由基础轴块更新。上位机手动操作统一写本站命令区，不能直接改内部轴命令或 PLC 反馈。GVL_motion 的运行许可、传感器和设备配置仍按下方“首次设备配置”接入。

## 与参考工程的对应关系

| 参考工程 | 当前四轴实现 |
| --- | --- |
| `TAble_zz1..21` 分段接收 | `GVL_motion.aUpload[段号,轴号,段内点号]`，21 个独立四轴接收段 |
| `YunSuan()` 拼入 `GVL.Table` | 全部段确认后，`xAssemble` 请求统一拼接，每扫描最多复制 1024 点/轴 |
| `yusuanwancheng` | `GVL_motion.xDataReady`，所有段拼接完后由 PLC 置 TRUE；下载完成不会自动置 TRUE |
| `move_init()` 移到首点 | 四个 MC_MoveAbsolute 全部完成并检查到位偏差 |
| `Table[t]` 每 2 ms 送点 | 四轴共用 `nSendPoint`，每 2 ms 各取自己的位置点 |
| 固定 Velocity=0、Acceleration=2000 | `Feed` 固定传 `Velocity=0`、`Acceleration=2000`、`Direction=1`，位置随点更新。PLC 内部速度用于减速停车 |

没有移植旧项目的主动吸收递推、水位采集、驱动器状态位地址或自定义回零寻边过程。基础回零采用 MC_Home，按当前设备的 NC 回零配置和原点输入执行。

## 容量、周期和内存

- 完整位置表：四轴各 2100000 点，`LREAL`，每轴点号 `0..2099999`。
- 分段接收区：21 段，每段四轴各 100000 点，`LREAL`。`aUpload[段号,轴号,段内点号]` 下标分别为 `0..20`、`1..4`、`0..99999`。
- 每段按轴排列，不按四轴逐帧交错；所有已确认段保持不变，接收期间不复制到执行表。第 1 段对应完整表 `0..99999`，第 2 段对应 `100000..199999`，依此类推。
- 固定间隔 2 ms，无额外插值。最大首末点时间差为 `(2100000-1)×0.002 = 4199.998 秒`，约 70 分钟；精确 60 分钟需要 1800001 点。
- 完整表与独立接收区各占 67.2 MB，合计 **134.4 MB（128.17 MiB）**，不含其它运行时开销。相对原来的单段复用方案增加 64 MB，以保留整条待拼接轨迹；目标 PLC 的可用内存和长时间运行能力仍需验证。
- PLC 与 NC SAF 周期均为 2 ms。PLC 优先级 7，NC SAF 优先级 4、NC SVB 优先级 8。
- 拼表按段、按轴调用有界 `MEMCPY`，每扫描最多复制 1024 点/轴，即四轴合计 32 KiB；批次不会跨过段尾。2100000 点需 2058 次拼接扫描，按 2 ms 名义约 4.116 秒，不含请求/反馈及调度开销。
- 整表数值检查由上位机在下发前完成；PLC 不再逐点扫描，状态 10 在一个扫描内检查四轴配置和启动就绪。拼表和运行仍需实测 2 ms 任务时间。

## 基础轴接口

`GVL_axis.Axis1..Axis4` 沿用以下内部命令和反馈；表中命令由 PLC 命令门从本站命令区转交，上位机读取状态统一使用 GVL_HMI：

| 字段 | 方向 | 含义 |
| --- | --- | --- |
| `xStart` | PLC 转交命令 | 保持型使能请求；撤销后先停车再撤使能 |
| `xStop` | PLC 转交命令 | 保持停止，松开后等待 MC_Stop 解锁 |
| `jogz` / `jogf` | PLC 转交命令 | 正反点动，松开减速；同时按下不运行 |
| `lrJogSpeed` | PLC 转交命令 | 正数，不能超过最大速度 |
| `gohome` | PLC 转交命令 | 上升沿启动 NC 标准回零 |
| `reset` | PLC 转交命令 | 上升沿复位该轴，须静止、轨迹已退出且停止已释放 |
| `lrActualPosition` / `lrSpeed` | PLC 写 | NC 实际位置、速度 |
| `xMotorRun` / `xHomed` | PLC 写 | 正在运动、已回零 |
| `xPositiveLimit` / `xNegativeLimit` / `xOriginSignal` | PLC 写 | 限位和原点反馈 |
| `xEnabled` / `xBusy` | PLC 写 | 使能成功、控制忙 |
| `xError` / `udiErrorId` | PLC 写 | 轴或功能块错误及原始错误码 |

轨迹过程中发出点动、回零、复位等手动命令会触发整组停车。点动在轨迹占用或联停后必须先释放按钮，才能重新按下运行。

ST_AxisAds 末尾增加了反馈字段。上位机按符号分别访问；如整结构传输，必须同步更新布局、对齐和大小，不应把旧反馈值整包写回。

## 首次设备配置

1. 在 XAE 引用管理器中确认 Tc2_MC2 正常解析，重新生成项目。
2. 保存的当前工程没有实际 I/O 设备和映射记录。将四个 `GVL_sy.axis[i].PlcToNc` 与 NC 对应轴 `FromPlc` 关联，将 NC `ToPlc` 与 `NcToPlc` 关联。
3. 按设备设置轴单位、比例、方向、软限位、跟随误差、目标位置监控、NC 标准回零方式和速度。
4. 将 `GVL_motion.axPositiveLimit`、`axNegativeLimit`、`axHomeSensor` 接到实际输入处理逻辑，统一 TRUE 表示触发。它们当前是普通 BOOL，尚未映射物理输入。
5. 设置 `GVL_motion.aConfig[1..4]`：

| 参数 | 含义 |
| --- | --- |
| `lrMinPosition` / `lrMaxPosition` | 允许位置范围，最小值小于最大值 |
| `lrMaxVelocity` | 最大速度，必须为正 |
| `lrMaxAcceleration` | 最大加速度绝对值，必须为正 |
| `lrStopDeceleration` | 停车减速度，正数且不大于最大加速度 |
| `lrStartTolerance` | 首点定位完成后与实际/设定位置的允许偏差，正数 |
| `lrInitVelocity` | 自动定位到轨迹首点的速度，正数且不超过最大速度 |

位置、速度、加速度均跟随 NC 单位，不预设毫米或角度。配置仅在所有轴静止、轨迹空闲时修改。参数默认全零，仍禁止发起运动。当前虚拟轴调试的运行许可由 MAIN 设置 TRUE；接实机前必须替换为安全继电器允许反馈，实际运动仍需控制权、有效 I/O 和完整参数。

6. 将 `xMotionPermit` 接入真实运行联锁。急停、驱动器 STO 等设备安全回路独立配置。
7. 先逐轴低速确认方向、限位、原点和回零，再联调轨迹。四轴须已使能、回零、静止且手动命令已释放。

## 上位机上传协议

本版替换上一版“复用单段接收区、边收边拼”的协议。接收数组改为三维，并增加 `xAssemble`、`nReceivedCount` 和 `udiReceivedSequence`，PC 必须同步更新下发地址和握手。反馈字段均由 PLC 写，PC 只读。

1. 上位机先读取 `GVL_motion.aConfig[1..4]` 的七项实际参数，按各轴限制预检首尾、数值、位置/速度/加速度、相邻点差和停车空间，合格才下发。确认 `xBusy=FALSE`、`xUploadBusy=FALSE`。有故障先复位，再将 xClear 给一个上升沿，确认 nReceivedCount=0、nLoadedCount=0、udiReceivedSequence=0、xDataReady=FALSE。
2. 设置新的非零 `udiUploadSequence`，与 udiAcceptedSequence 不同；设置整条轨迹总点数 `nPointCount` 和 `nSampleTimeUs=2000`。整条轨迹所有上传段共用这些元数据。
3. 按 `段号=nUploadOffset/100000` 写该段四轴的全部位置数据：`aUpload[段号,1..4,0..本段点数-1]`。非末段必须 100000 点/轴；末段只写剩余点。四轴写入均成功后，设置 nUploadOffset、nUploadCount，给 xUpload 一个上升沿。
4. 等待 `udiReceivedSequence=本次轨迹序号`、`nReceivedCount=nUploadOffset+nUploadCount` 且无故障，再写下一独立段。`xUploadBusy=FALSE` 不表示段请求已确认；已确认段禁止覆盖。xUpload 回 FALSE 并至少保持一个 PLC 扫描后才能提交下一段。
5. 下一段 nUploadOffset 必须等于当前 nReceivedCount。不能漏段、重复段或超出总点数；总点数、采样周期和整表序号必须保持一致。下载期间 nLoadedCount 始终为 0，xDataReady 为 FALSE。
6. 全部段确认后，PC 单独给 `xAssemble` 一个上升沿，通知 PLC 下发完成。PLC 进入状态 5，xUploadBusy=TRUE，统一拼接到内部四轴连续表。等待 `nLoadedCount=nPointCount`、`xDataReady=TRUE`、`xUploadBusy=FALSE` 且无故障，才算拼表完成。拼接期间不得写任何接收段或改变整表元数据；完成后也不会自动启动运动。
7. 开始独立的心跳通信循环，每 100~200 ms 改变 `udiHeartbeat`。启动检查和运动期间超过 1 秒不变化会联停；上传阶段不要求心跳。
8. 上位机准备前及发启动沿前重读参数，与本次预检快照逐项比较；改变时拒绝启动并要求重新发送。四轴就绪、xStop=FALSE 时，给 xStart 一个上升沿。PLC 检查表完整性、配置及就绪后自动移到首点，不再逐点检查整表；全部到位后才激活外部给定并推进共同点号。
9. 监视 xBusy、xRunning、xDone、xError、udiErrorId、nState、nCurrentPoint。xRunning 只表示正在推进位置表，不包括首点定位和停止阶段。
10. 正常结束保持末点，不自动返回零位。xDone 保持到清表、复位或下次启动。再次执行需清表并使用新序号重新上传，避免旧启动沿重放。

PC 使用 ADS 原始块写入时，先解析 aUpload 的实际 IndexGroup/IndexOffset。段号 s、轴号 a、段内起点 k 对应相对字节偏移 `((s*4+(a-1))*100000+k)*8`，本次长度为 `点数*8` 字节；每次写入限制在当前轴当前段内。不能把四轴交错排列后直接写入，也不能把单个 LREAL 元素的符号句柄当作任意长度数组句柄。重新下载或在线变更 PLC 后重新解析符号地址。

例如总点数 100003：PC 写段 0 的四轴各 100000 点并等待接收确认，再写段 1 的四轴各 3 点并等待接收确认；此时 nReceivedCount=100003、nLoadedCount=0、xDataReady=FALSE。PC 再发 xAssemble，PLC 才将两段统一拼为完整表。

拼表过程中元数据变化或新的 Upload/Clear/Assemble 请求会报 1001；内存复制失败报 1012，不发布完整表就绪。故障复位后可用原序号重新 xAssemble，从第 0 点重拼。下载时漏段/错段可复位后从 nReceivedCount 指示的下一段继续；换轨迹必须先清表。接收确认是 PC 声明本段四轴已写完，不是内容校验或原子事务，PC 必须等待所有 ADS 写入成功，PLC 不能检测绕过协议直接覆盖数组的行为。所有请求位均须回 FALSE 并保持至少一个 PLC 扫描，再产生下次上升沿。

## 轨迹规划、停止和状态

上位机规划平滑位置表。首两点必须相等、末两点必须相等，且首尾速度平滑趋于零；仅重复端点不能使任意突变曲线变平滑。PLC 内部使用：

- `v[k]=(p[k+1]-p[k-1])/(2×0.002)`
- `a[k]=(p[k+1]-2p[k]+p[k-1])/0.002²`
- 首末点 v、a 为零。位置量化噪声会被二阶差分放大，超加速度的表由上位机在下发前拒绝。

上位机发送前检查位置范围、差分速度、差分加速度、相邻点位置增量和停车空间；PLC 运行联锁、心跳和停止流程仍保留。停车边界估计为 `p+v×|v|/(2d)+v×0.002`，不包含驱动通信延迟、实际跟随误差和额外安全余量，不能代替设备软硬限位。

首点定位最多等待 60 秒。任一轴异常、限位、撤使能、撤许可、手动命令冲突、停止或心跳超时均联停。定位阶段用 MC_Stop；轨迹阶段从最后一个给定点的 PLC 内部计算速度开始，按配置减速度生成停车点位，再退出外部给定并确认静止。减速未做 jerk 平滑，各轴停稳时刻、距离可能不同，不保持四轴路径比例。实际故障轴由 NC/驱动器保护决定停机行为，普通 PLC 联停不能代替安全停机。

| nState | 含义 |
| --- | --- |
| 0 | 空闲/等待下一段 |
| 5 | 全部段下发后统一分周期拼表，仅 xUploadBusy 为 TRUE，不占用基础轴控制 |
| 10 | 单扫描检查配置有效与轴就绪，xBusy=TRUE |
| 15 | 四轴自动定位到各自轨迹首点 |
| 20 | 等待外部给定全部激活，5 秒超时 |
| 30 | 每 2 ms 同步取点 |
| 40 | 保持静止末点 |
| 50 | 联停减速 |
| 60 | 等待外部给定退出 |
| 70 | 等待实际静止和功能块释放 |
| 90 | 故障保持，等待复位 |

| udiErrorId | 含义 |
| --- | --- |
| 1001 | 上传元数据、段偏移、数量、采样周期或序号错误，或整表未到齐 |
| 1002 | 轴参数无效 |
| 1003 | 旧版整表数值校验故障；新版由上位机预检报告具体项目，不再生成此码 |
| 1004 | 四轴未就绪或首点定位偏差过大 |
| 1005 | 旧版相邻点跳变故障；新版由上位机预检，不再生成此码 |
| 1006 | 心跳超时 |
| 1007 | 联锁、命令冲突或外部给定意外退出（正常人工停止独立处理） |
| 1008 | 外部给定激活超时 |
| 1009 | 外部给定退出或等待静止超时，保持占用 |
| 1010 | 某轴错误或 NC 反馈 I/O 无效 |
| 1011 | 首点定位超过 60 秒 |
| 1012 | 拼表的内存复制返回字节数异常，完整表不就绪 |
| 其它 | MoveAbsolute、Stop、外部给定 Enable/Disable 的原始错误码 |

关闭外部给定失败时保持占用。xReset 新上升沿使 Disable 请求重试，确认退出和静止后再给新复位沿清组故障。各轴错误仍需各轴 reset。

## 当前验证边界

离线检查脚本使用 Python 标准库运行。`tests/verify_trajectory.py` 检查项目 XML、文件引用、ST 控制块结构、数组边界、位置差分、平滑位置表及 1000 组停车数值；`tests/verify_upload_assembly.py` 直接解释实际 ST 的状态 0/5/10，检查整表完成请求、所有容量边界、四轴复制范围、错段/漏段/序号变化、提前启动、复制失败和重拼。内存复制由受检模拟器替代；测试不执行完整 PLC/NC 状态机，也不验证 ADS 数据传输或实机运动。

本次 27 项离线检查通过。已检测到本机安装的 XAE，并在临时工程副本尝试离线自动化编译，但构建调用返回 `HRESULT E_FAIL`，未取得 TwinCAT 编译通过的结果。未做 PLC 下载、在线激活、实机运动、60 分钟连续运行或 2 ms 实时性能测试。

参考项目只读取；位置表修改前备份：`C:\Users\75881\AppData\Local\Temp\TwinCAT_NB_before_position_table_20261015_094405`。

## switch 配套接口

上位机命令写入各站自己的 `GVL_control.aStation[站号].aAxis[轴号]`。`MAIN` 在四个基础轴块之后发布 `GVL_HMI.stMonitor`。例如正向点动使用邮箱的 `jogz`，界面使能状态读取监控帧中的 `xEnabled`。完整布局见[上位机监控接口](../../docs/PlcMonitoringContract.md)。

独立 PLC 编辑目录没有 Git 仓库；可审查源码副本同步到 `switch/PLC/TwinCAT_NB`，与上位机配置一同版本管理。后续外部目录的修改需同步副本。详见 switch 仓库的 `docs/TwinCAT_NB_Integration.md`。

## 三站控制权与命令入口

三站编码 1 造波控制室、2 拖车本地、3 远程操作室。采用纯软件申请：三站均可提交申请，PLC 根据心跳、运行锁和站号优先级仲裁，不依赖现场选择/授权开关。运行锁涵盖轨迹、点动、回原、减速、运动块 Busy 和尚未消费的运动命令；运行中拒绝高优先级接管和当前端释放，被拒绝请求不排队。

本说明前文 `GVL_axis.Axis1..4` 的命令字段现在为内部执行值。上位机实际写入 `GVL_control.aStation[本站号].aAxis[轴号]`，反馈统一读取 GVL_HMI.stMonitor。PLC 每扫描只接纳授权站邮箱，交接清空旧命令，新站重新发动作。轨迹接口保留，轨迹启动同样需要有效控制权，自动页面已新增发送、自动准备、启动和停止入口。

失联时撤命令并停车，停稳前不交接；停稳后清除旧 Owner，恢复连接不自动重放动作。细节见 switch 的 `docs/ControlAuthorityRules.md`。

## 整块监控接口

`GVL_HMI.stMonitor` 为 `ST_MachineMonitor`，版本 4 / 164 字节，按 1 字节对齐；嵌套四个 `ST_AxisMonitor`（每轴 22 字节）。FB_HmiFeedback 在四轴块执行后集中发布，全局心跳保持约 500 ms 递增。上位机通过 AdsMonitorSnapshot 配置一次读取，失败时整帧不可用，布局版本不符时提示更新 PLC。旧五项独立监控变量和 GVL_pc 兼容层已删除，保留完整故障码及轨迹诊断；控制命令仍进入授权站邮箱。整块读不保证跨任务原子快照，未部署前不能报告实测提速。

## 造波页会话

上位机已接入导入、分段发送、拼表确认、自动使能/必要回原、启动和停止。nCommandStation 必须等于有效 Owner，nUploadStation 为 PLC 锁存反馈；交接/失联使旧表失效。aStation[].xWaveSession 锁住发送和自动准备间隙，失联后忽略会话保持位。原始请求沿先消费再检查授权，避免未授权保持位在以后取得权限时自动执行。

正常人工停止发布 xStopped 和页面状态 5，实际故障仍保持 Error。新增轴 xStopped 区分 MC_Stop.Done 与 Busy 释放；监控 xAxesStopped 先确认停稳，再撤停止保持位并等待 xAxesIdle。新监控结构体版本 4 / 164 字节，详细两端流程见 switch/docs/WaveOperation.md。未做在线下载或实机运动验证。
