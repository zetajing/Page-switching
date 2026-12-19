using System.Text;

namespace Page_switching;

internal static class OperationJournal
{
    private static readonly object FileLock = new();

    internal static event Action<string>? EntryAdded;

    internal static string FilePath => GetFilePath(DateTime.Now);

    internal static string DirectoryPath => ResolveDirectory(AppSettings.Read("OperationLogDirectory"));

    // 日志可选程序目录内的子目录，旧版配置指向外部时使用程序目录下的 Operations。
    internal static string ResolveDirectory(string? configuredDirectory)
    {
        string default_directory = ProgramDataPaths.InProgramDirectory("Operations");
        if (string.IsNullOrWhiteSpace(configuredDirectory))
        {
            return default_directory;
        }

        string expanded = Environment.ExpandEnvironmentVariables(configuredDirectory.Trim());
        string directory = Path.GetFullPath(expanded, AppContext.BaseDirectory);
        if (!ProgramDataPaths.IsInProgramDirectory(directory))
        {
            return default_directory;
        }

        return directory;
    }

    internal static void Record(string page, string message)
    {
        // 同一条记录只取一次时间，避免整点时日志内容和文件名分属两个小时。
        DateTime now = DateTime.Now;
        var entry = $"{now:yyyy-MM-dd HH:mm:ss.fff}  [{page}] {message}";
        try
        {
            AppendLogFile(now, entry);
        }
        catch (Exception ex)
        {
            entry += $"  [写入日志失败：{ex.Message}]";
        }

        // 文件写入失败也继续归档原始消息，失败提示只附在界面显示的记录上。
        DatabaseArchive.RecordOperation(now, page, message);

        // 在文件锁外通知主窗体，避免界面回调占用写入锁。
        try
        {
            EntryAdded?.Invoke(entry);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("更新操作日志界面失败：" + ex);
        }
    }

    private static void AppendLogFile(DateTime time, string entry)
    {
        string path = GetFilePath(time);
        lock (FileLock)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.AppendAllText(path, entry + Environment.NewLine, Encoding.UTF8);
        }
    }

    private static string GetFilePath(DateTime date) =>
        Path.Combine(DirectoryPath, $"{date:yyyy-MM-dd_HH}.log");
}
