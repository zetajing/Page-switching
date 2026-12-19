using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Page_switching;

// 独立观测服务：一个后台循环、一个客户端、逐行落盘；不执行任何运动命令。
internal sealed class AxisRuntimeMonitoringService
{
    private const int SAMPLE_INTERVAL_MS = 100;
    private const int READ_RETRY_DELAY_MS = 1000;
    private const int FINAL_OBSERVATION_MS = 600;
    private const int SHUTDOWN_WAIT_SECONDS = 2;
    private const string CSV_HEADER = "ReadCompletedAt,ReadMilliseconds,Heartbeat,AcceptedSequence,"
        + "ControlOwner,Running,FeedbackInvalid,Outcome,Axis1Position,Axis1Speed,Axis2Position,Axis2Speed,"
        + "Axis3Position,Axis3Speed,Axis4Position,Axis4Speed";

    private readonly object _gate = new();
    private readonly Func<IAxisMonitoringSource> _source;
    private readonly IAxisMonitoringClock _clock;
    private readonly Func<(AxisMonitoringProfile? Profile, string? Error)> _load;
    private readonly string _directory;
    private readonly Action<string> _log;
    private Task _worker = Task.CompletedTask;
    private Run? _current;

    private sealed class Run(AxisMonitoringCounter counter)
    {
        internal readonly AxisMonitoringCounter Counter = counter;
        internal readonly CancellationTokenSource Cancellation = new();
        internal string? RequestedReason;

        // 文件和只读连接只由本次后台任务使用，退出时统一释放。
        internal string? DirectoryPath;
        internal StreamWriter? Writer;
        internal IAxisMonitoringSource? Source;
    }

    internal AxisRuntimeMonitoringService(AxisServiceOptions options) : this(
        () => new AdsAxisMonitoringSource(options), new AxisMonitoringClock(), () => AxisMonitoringSettings.Load(),
        ProgramDataPaths.InProgramDirectory("AxisMonitoring"),
        message => OperationJournal.Record("运行超限统计", message))
    { }

    // 时钟和只读来源可替换，离线验证不连接真实 ADS。
    internal AxisRuntimeMonitoringService(Func<IAxisMonitoringSource> source, IAxisMonitoringClock clock,
        Func<(AxisMonitoringProfile? Profile, string? Error)> load, string directory, Action<string> log)
    {
        _source = source;
        _clock = clock;
        _load = load;
        _directory = directory;
        _log = log;
    }

    internal AxisMonitoringReport? Latest
    {
        get
        {
            lock (_gate)
            {
                return _current?.Counter.Snapshot();
            }
        }
    }

    internal void Start(uint sequence, ushort station, uint heartbeat)
    {
        lock (_gate)
        {
            var loaded = _load();
            // 上一采集/写盘尚未退出时，不并发启动下一份采样，也不阻断运动。
            bool is_busy = !_worker.IsCompleted;
            if (is_busy)
            {
                loaded = (null, "上一采样任务尚未结束，未统计。");
            }

            var counter = new AxisMonitoringCounter(sequence, station, heartbeat, _clock.UtcNow,
                loaded.Profile, loaded.Error);
            var run = new Run(counter);
            _current = run;
            if (is_busy)
            {
                run.Cancellation.Dispose();
                _ = Task.Run(() => Log(run.Counter.Snapshot().Format()));
                return;
            }

            _worker = Task.Run(() => SampleAsync(run));
        }
    }

    // 停止按钮只先登记原因；继续观察到离开 Running，不能把停车前的有效执行样本提前丢掉。
    internal void NoteEnding(string reason)
    {
        lock (_gate)
        {
            if (_current is { } run && !run.Counter.Finished)
            {
                run.RequestedReason = reason;
            }
        }
    }

    internal void Complete(string reason, bool immediately = false)
    {
        lock (_gate)
        {
            if (_current is not { } run || run.Counter.Finished) return;
            run.RequestedReason ??= reason;
            // 正常收尾留一次只读观察机会，避免运动线程先结束就把完整报告误标缺测。
            // 不等待这个任务；软件关闭则立即取消，并在 StopAsync 中执行有界清理。
            try
            {
                if (immediately)
                {
                    run.Cancellation.Cancel();
                }
                else
                {
                    run.Cancellation.CancelAfter(FINAL_OBSERVATION_MS);
                }
            }
            catch (Exception ex)
            {
                run.Counter.NoteIncomplete("取消采样失败：" + ex.Message);
            }
        }
    }

    internal async Task StopAsync()
    {
        Task worker;
        lock (_gate)
        {
            Complete("软件退出/统计停止", immediately: true);
            worker = _worker;
        }

        try
        {
            await worker.WaitAsync(TimeSpan.FromSeconds(SHUTDOWN_WAIT_SECONDS)).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // 超时只结束等待，尚未退出的任务仍负责释放自己的连接和文件。
            lock (_gate)
            {
                _current?.Counter.NoteIncomplete("统计清理超过2秒，记录可能未完成。");
            }
            Log("统计清理未确认；不阻塞运动服务释放，原始记录可能不完整。");
        }
        catch (Exception ex)
        {
            Log("统计清理失败：" + ex.Message);
        }
    }

    private async Task SampleAsync(Run run)
    {
        var token = run.Cancellation.Token;
        long next_sample_ms = _clock.Milliseconds;
        long retry_at_ms = next_sample_ms;
        string? last_read_error = null;
        try
        {
            await OpenRecordingAsync(run).ConfigureAwait(false);
            while (true)
            {
                lock (_gate)
                {
                    if (run.Counter.Finished) break;
                }

                // 正常按计划采样。上次读取失败时，还要等到重试间隔结束。
                token.ThrowIfCancellationRequested();
                long due_ms = Math.Max(next_sample_ms, retry_at_ms);
                long wait_ms = due_ms - _clock.Milliseconds;
                if (wait_ms > 0)
                {
                    int delay_ms = (int)Math.Min(wait_ms, int.MaxValue);
                    await _clock.DelayAsync(delay_ms, token).ConfigureAwait(false);
                }

                token.ThrowIfCancellationRequested();
                long started_ms = _clock.Milliseconds;
                AxisMonitoringReading? reading = null;
                string outcome;
                DateTimeOffset completed;
                double elapsed_ms;
                var transitions = new List<string>();
                try
                {
                    run.Source ??= _source();
                    reading = await run.Source.ReadAsync(token).ConfigureAwait(false);

                    // 记录上位机读取完成时间。取消后才返回的旧样本不能计入报告。
                    token.ThrowIfCancellationRequested();
                    completed = _clock.UtcNow;
                    elapsed_ms = _clock.Milliseconds - started_ms;
                    lock (_gate)
                    {
                        outcome = run.Counter.Observe(reading.Frame, reading.FeedbackInvalid,
                            completed, elapsed_ms, transitions, run.RequestedReason);
                    }

                    if (last_read_error is not null)
                    {
                        Log("只读采样恢复；之前缺测仍保留在本次报告。");
                        last_read_error = null;
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    completed = _clock.UtcNow;
                    elapsed_ms = _clock.Milliseconds - started_ms;
                    outcome = "读取失败：" + ex.Message;
                    lock (_gate)
                    {
                        run.Counter.Fail(outcome);
                        run.Counter.NoteReadTime(elapsed_ms);
                    }

                    if (last_read_error != ex.Message)
                    {
                        Log(outcome);
                        last_read_error = ex.Message;
                    }

                    run.Source?.Dispose();
                    run.Source = null;
                    retry_at_ms = _clock.Milliseconds + READ_RETRY_DELAY_MS;
                }

                // 在锁外记录超限变化和原始数据。退出 Running 的最后一帧也需要落盘。
                foreach (string transition in transitions)
                {
                    Log(transition);
                }
                await WriteSampleAsync(run, completed, elapsed_ms, reading, outcome).ConfigureAwait(false);

                lock (_gate)
                {
                    if (run.Counter.Finished) break;
                }

                // 从上一个计划时刻往后推，不从本次读取结束时重新计时。
                next_sample_ms += SAMPLE_INTERVAL_MS;
                long now_ms = _clock.Milliseconds;
                if (next_sample_ms <= now_ms)
                {
                    // 已到期的采样机会记为跳过，直接等下一个未来时刻，不突发补读。
                    long skipped = (now_ms - next_sample_ms) / SAMPLE_INTERVAL_MS + 1;
                    lock (_gate)
                    {
                        run.Counter.Skip(skipped);
                    }
                    next_sample_ms += skipped * SAMPLE_INTERVAL_MS;
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // 未收到正常结束帧时，finally 仍会保存不完整的统计结果。
            return;
        }
        catch (Exception ex)
        {
            string error = "采样任务失败：" + ex.Message;
            lock (_gate)
            {
                run.Counter.Fail(error);
            }
            Log(error);
        }
        finally
        {
            await FinishRecordingAsync(run).ConfigureAwait(false);
        }
    }

    private async Task OpenRecordingAsync(Run run)
    {
        try
        {
            AxisMonitoringReport initial;
            lock (_gate)
            {
                initial = run.Counter.Snapshot();
            }

            string start_time = initial.StartedAt.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string folder = start_time + "-" + initial.RunId.ToString("N");
            run.DirectoryPath = Path.Combine(_directory, folder);
            Directory.CreateDirectory(run.DirectoryPath);
            lock (_gate)
            {
                run.Counter.DirectoryPath = run.DirectoryPath;
            }

            // UTF-8 BOM 便于 Excel 识别中文。初始报告保留本场阈值，结束后再替换为最终报告。
            string csv_path = Path.Combine(run.DirectoryPath, "samples.csv");
            run.Writer = new StreamWriter(csv_path, false, new UTF8Encoding(true));
            await run.Writer.WriteLineAsync(CSV_HEADER).ConfigureAwait(false);
            await SaveSummaryAsync(run.DirectoryPath, initial).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            StorageError(run, ex);
        }
    }

    private async Task WriteSampleAsync(Run run, DateTimeOffset completed, double elapsed_ms,
        AxisMonitoringReading? reading, string outcome)
    {
        if (run.Writer is null) return;

        try
        {
            string line = CsvRow(completed, elapsed_ms, reading, outcome);
            await run.Writer.WriteLineAsync(line).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // 写盘失败后继续内存统计，停止使用故障文件。
            StorageError(run, ex);
            try
            {
                run.Writer.Dispose();
            }
            catch (Exception dispose_error)
            {
                StorageError(run, dispose_error);
            }
            run.Writer = null;
        }
    }

    private async Task FinishRecordingAsync(Run run)
    {
        try
        {
            run.Source?.Dispose();
        }
        catch (Exception ex)
        {
            Log("采样连接释放失败：" + ex.Message);
        }

        try
        {
            if (run.Writer is not null)
            {
                await run.Writer.DisposeAsync().ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            StorageError(run, ex);
        }

        // 页面可能继续查看已结束的报告，不让报告持有已释放的连接和文件对象。
        run.Source = null;
        run.Writer = null;

        AxisMonitoringReport final;
        lock (_gate)
        {
            // 已观察到正常退出时 Finish 保留原结论，否则按未确认完整起止处理。
            run.Counter.Finish(_clock.UtcNow, run.RequestedReason ?? "采样任务结束", true);
            final = run.Counter.Snapshot();
        }

        if (run.DirectoryPath is not null)
        {
            try
            {
                await SaveSummaryAsync(run.DirectoryPath, final).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                StorageError(run, ex);
                lock (_gate)
                {
                    final = run.Counter.Snapshot();
                }
            }
        }
        Log(final.Format());
        run.Cancellation.Dispose();
    }

    private void StorageError(Run run, Exception error)
    {
        lock (_gate)
        {
            run.Counter.NoteStorageFailure(error.Message);
        }
        Log("运行统计记录保存失败，不改变运动状态：" + error.Message);
    }

    private void Log(string message)
    {
        try
        {
            _log(message);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("运行监测日志失败：" + ex);
        }
    }

    private static async Task SaveSummaryAsync(string path, AxisMonitoringReport report)
    {
        string target = Path.Combine(path, "summary.json");
        string temporary = target + ".tmp";
        try
        {
            string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
            await File.WriteAllTextAsync(temporary, json).ConfigureAwait(false);
            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private static string CsvRow(DateTimeOffset at, double elapsed, AxisMonitoringReading? reading, string outcome)
    {
        var fields = new List<string>
        {
            at.ToString("O"),
            elapsed.ToString("G17", CultureInfo.InvariantCulture)
        };

        if (reading is not null)
        {
            var frame = reading.Frame;
            fields.Add(frame.Heartbeat.ToString(CultureInfo.InvariantCulture));
            fields.Add(frame.AcceptedSequence.ToString(CultureInfo.InvariantCulture));
            fields.Add(frame.ControlOwner.ToString(CultureInfo.InvariantCulture));
            fields.Add(frame.Running.ToString());
            fields.Add(reading.FeedbackInvalid.ToString());
            fields.Add(outcome);
            foreach (var axis in new[] { frame.Axis1, frame.Axis2, frame.Axis3, frame.Axis4 })
            {
                fields.Add(Number(axis.ActualPosition));
                fields.Add(Number(axis.Speed));
            }
        }
        else
        {
            // 读取失败时保留时间、耗时和原因。PLC 状态及四轴位置、速度均留空。
            fields.AddRange(new[] { "", "", "", "", "", outcome });
            for (int i = 0; i < AxisMonitoringProfile.AXIS_COUNT; i++)
            {
                fields.Add("");
                fields.Add("");
            }
        }

        // 错误信息可能含逗号和引号，按 CSV 规则转义。
        return string.Join(",", fields.Select(field => "\"" + field.Replace("\"", "\"\"") + "\""));
    }

    // CSV保留NaN/Infinity文本便于定位轴和字段；计数器已将它们排除，不能写成0。
    private static string Number(double value) => value.ToString("G17", CultureInfo.InvariantCulture);
}
