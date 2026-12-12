using System.Diagnostics;
using System.Text;

namespace Page_switching;

internal static class LegacyProgramRunner
{
    // 原程序通过工作目录内的参数文件传递输入。每个任务使用独立目录。
    internal static async Task RunAsync(string program, string parameterName,
        Func<string, string[]> prepare, string destination, CancellationToken cancellationToken,
        Action<string>? validate = null)
    {
        var directory = WaveProgramSettings.ProgramDirectory;
        var executable = Path.Combine(directory, program);
        if (string.IsNullOrWhiteSpace(directory) || !File.Exists(executable))
            throw new FileNotFoundException("请在系统配置的波形程序目录中选择包含 " + program + " 的目录。", executable);
        var fullDestination = Path.GetFullPath(destination);
        Directory.CreateDirectory(Path.GetDirectoryName(fullDestination)!);
        var work = Path.Combine(WaveProgramSettings.WorkDirectory, "runtime", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        var output = Path.Combine(work, "output.csv");
        foreach (var source in Directory.EnumerateFiles(directory))
            if (new[] { ".dll", ".dat", ".csv" }.Contains(Path.GetExtension(source).ToLowerInvariant()))
                File.Copy(source, Path.Combine(work, Path.GetFileName(source)), true);
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var values = prepare(work);
        // 支持文件可能包含以前的输出，只接受本次进程生成的结果。
        if (File.Exists(output)) File.Delete(output);
        await File.WriteAllTextAsync(Path.Combine(work, parameterName), string.Join("\r\n", values) + "\r\n",
            Encoding.GetEncoding(936), cancellationToken);
        await RunProcessAsync(executable, work, cancellationToken);
        if (!File.Exists(output) || new FileInfo(output).Length == 0)
            throw new InvalidDataException("计算程序没有产生有效输出。任务目录：" + work);
        // 先解析再发布，旧程序报成功但文件损坏时不覆盖用户文件。
        if (validate is null) LegacyWaveSignal.Read(output);
        else validate(output);
        var pending = fullDestination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.Copy(output, pending); File.Move(pending, fullDestination, true); }
        finally { if (File.Exists(pending)) File.Delete(pending); }
        OperationJournal.Record("旧计算程序", program + " 完成，输出：" + fullDestination);
    }

    private static async Task RunProcessAsync(string executable, string work,
        CancellationToken cancellationToken)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(executable)
            {
                WorkingDirectory = work, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardError = true, RedirectStandardOutput = true
            }
        };
        process.Start();
        var errors = process.StandardError.ReadToEndAsync();
        var messages = process.StandardOutput.ReadToEndAsync();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(3));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(true);
            if (!cancellationToken.IsCancellationRequested) throw new TimeoutException("旧计算程序超过3分钟，已终止。任务目录：" + work);
            throw;
        }
        var diagnostics = (await errors) + (await messages);
        const int STACK_OVERFLOW = 170;
        string program = Path.GetFileName(executable);
        // 原版 WP-7 在部分长序列上会栈溢出，保留用户选择的点数和已有文件。
        if (program == "WP-7.exe" && process.ExitCode == STACK_OVERFLOW)
        {
            throw new InvalidOperationException(
                "WP-7.exe 栈溢出（退出码 170），请减少采样点数后重试。原文件未更改。");
        }
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"{program} 退出码 {process.ExitCode}：{diagnostics}");
        }
    }
}
