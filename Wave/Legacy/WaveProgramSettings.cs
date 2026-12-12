
namespace Page_switching;

// 只保存波形计算程序的目录，不包含PLC或机械参数。
internal static class WaveProgramSettings
{
    internal static string WorkDirectory => ProgramDataPaths.InProgramDirectory("WavePrograms");

    internal static string ProgramDirectory
    {
        get
        {
            var configured = AppSettings.Read("WaveProgramDirectory")?.Trim();
            if (!string.IsNullOrEmpty(configured)) return configured;
            // 部署时优先使用随上位机放置的两个计算程序。
            if (File.Exists(Path.Combine(WorkDirectory, "WP-5-6.exe")) &&
                File.Exists(Path.Combine(WorkDirectory, "WP-7.exe")))
            {
                return WorkDirectory;
            }
            var source = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                "宁波材料所", "旧项目参考", "上位机程序20241111_开展到210w", "MYAPP_TJU_20240609_5_中断型_1AXIS_2m",
                "MYAPP_TJU_20240609_5_中断型_1AXIS_2m", "bin", "Debug");
            return Directory.Exists(source) ? source : "";
        }
    }
}
