namespace Page_switching;

// 本程序自动生成的文件与运行配置放在同一个程序目录下。
internal static class ProgramDataPaths
{
    // 以程序所在目录为准，从快捷方式启动时工作目录可能不同。这里只拼接路径，不创建文件。
    internal static string InProgramDirectory(string name)
    {
        return Path.Combine(AppContext.BaseDirectory, name);
    }

    // 允许程序目录本身（相对路径为 .）和其子目录。不同盘符时相对路径仍是绝对路径。
    internal static bool IsInProgramDirectory(string full_path)
    {
        string relative_path = Path.GetRelativePath(AppContext.BaseDirectory, full_path);
        if (Path.IsPathRooted(relative_path))
        {
            return false;
        }

        // 只排除上级目录和以“..\”开头的路径，保留“..备份”这类合法目录名。
        string parent_prefix = ".." + Path.DirectorySeparatorChar;
        bool is_outside = relative_path == ".." || relative_path.StartsWith(parent_prefix, StringComparison.Ordinal);
        return !is_outside;
    }
}
