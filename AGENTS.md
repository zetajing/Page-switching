# 宁波材料所造波上位机

本项目使用 .NET 8 WinForms 和 TwinCAT ADS。沿用全局编程规范，新增或修改的关键逻辑写中文注释。
保留用户已有修改，验证后只提交本次变更，推送当前任务分支并核对远程结果。

## 先确认修改边界

- 自动造波控制逻辑暂不调整。PLC 暂时只保留现有手动控制，旧 PLC 功能等待用户补充。
- CH2–6 的设备协议未确认，不得复制 CH1 数据或按真实采集启用。
- 默认离线验证和只读诊断。实际设备写入、PLC 下载、强制变量及运动须有明确授权。

## 页面与调用入口

- 主界面使用 [main_page.cs](Forms/main_page.cs) 的 `NavigateTo` 统一切页，保持 Designer 可编辑。
  操作及结果在主窗体显示并记录。导航、清空日志等简单操作保持直接。
- 手动控制从 [manual.cs](panel/manual.cs) 进入 [Axis.cs](Axis/ManualControl/Axis.cs)，
  再查 [AxisService.Manual.cs](Axis/ManualControl/AxisService.Manual.cs) 和 ADS 读写。
  按钮中能直接找到具体轴动作，保留共享的命令保护和设备状态管理。
- 跟踪规则波生成时，从 [RegularWavePage.cs](panel/RegularWavePage.cs) 的 `GenerateRequested`
  查到 [waveform.cs](panel/waveform.cs) 的订阅，再看 [波形生成服务](Wave/Generation/WaveformGeneratorService.cs)。
  修改事件转发时，区分子页面按钮入口与父页面处理方法的名称，避免同名跳转。

## 手动控制与反馈

普通命令、停止和点动各有受理条件。保留异步、超时、取消、互锁、反馈确认和异常处理。
核对反馈时查 [AxisService.Feedback.cs](Axis/Feedback/AxisService.Feedback.cs)，区分命令、设定和实际值。

- **单轴回零**先固定目标轴，命令受理后再读取该轴的回零偏移并调用 `axis.HomeAsync`。
- **使能和取消使能**区分命令发送与实际反馈，保留重复请求拦截、反向请求处理、取消旧等待和过滤过期反馈。
- **停止**保留独立处理流程，避免普通命令的忙碌判断挡住停止请求。取消等待不能视为设备已停止。
- **点动**要能分别跟踪按下、启动、请求停止和确认停稳。方向信号清除不能视为电机已停稳。
  修改时核对快速松手、鼠标移出、启动未完成就松手、切轴、切页、关闭软件、通信中断及上次点动未结束又反向按下。

## 造波计算与设备资料

修改造波计算、轴点位转换或波形修正前，先读 [造波计算讨论记录](docs/WaveGenerationNotes.md)。
文档中的示例参数未经设备确认。

- 已确认设备为摇板式，上方电机丝杆驱动。铰链位置、连接几何和 PLC 轴单位尚未确认，
  不能直接把水面高程或摇板角度当作丝杆点位。
- [原图](docs/assets/wavemaker/) 记录 4 组板、每组宽 1.74 m、池宽 7 m、板摆动范围 ±20°。
  铰链到板顶初步设计高度 1.5 m，不能当作水深或已确认的驱动力臂。设计指标不能视为现场实测结果。

## 离线验证

在仓库根目录按改动范围选择检查。上位机代码使用 `dotnet build "Page switching.csproj"` 编译。

| 改动范围 | 离线检查命令 | 主要检查内容 |
| --- | --- | --- |
| 手动控制 | `python tests/verify_manual_ui.py` | 按钮反馈、并发拦截、停止请求 |
| 页面布局 | `python tests/verify_page_layout.py` | 小窗口及缩放布局 |
| ADS 监控 | `python tests/verify_ads_monitor.py` | 模拟重连和整帧数据质量 |
| 最终轴点位 | `python tests/verify_wave_point_validator.py` | 点位预检，不覆盖造波计算与发送 |

交付时分别说明编译、离线测试和实机验证情况。离线结果不能证明现场 PLC 已下载或真实轴动作正常。
