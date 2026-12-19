using System.Text.Json;
using System.Text.Json.Serialization;

namespace Page_switching;

// 分析用阈值，不写入 PLC，也不改变轴的运动配置。
internal sealed record AxisMonitoringThreshold(
    [property: JsonRequired] double MinPosition,
    [property: JsonRequired] double MaxPosition,
    [property: JsonRequired] double MaxSpeed);

internal sealed record AxisMonitoringProfile(
    [property: JsonRequired] int SchemaVersion,
    [property: JsonRequired] string Version,
    [property: JsonRequired] DateTimeOffset SavedAt,
    [property: JsonRequired] AxisMonitoringThreshold[] Axes)
{
    internal const int SCHEMA_VERSION = 1;
    internal const int AXIS_COUNT = 4;

    internal void Validate()
    {
        // SchemaVersion 表示文件格式，Version 区分每次保存的阈值。
        bool has_version = SchemaVersion == SCHEMA_VERSION && !string.IsNullOrWhiteSpace(Version);
        if (!has_version || Axes is null || Axes.Length != AXIS_COUNT)
        {
            throw new InvalidDataException("监测配置不完整或版本不支持，需要完整四轴阈值。");
        }

        for (int i = 0; i < Axes.Length; i++)
        {
            var axis = Axes[i];
            bool is_position_valid = axis is not null
                && double.IsFinite(axis.MinPosition)
                && double.IsFinite(axis.MaxPosition)
                && axis.MinPosition < axis.MaxPosition;
            bool is_speed_valid = axis is not null && double.IsFinite(axis.MaxSpeed) && axis.MaxSpeed > 0;

            if (!is_position_valid || !is_speed_valid)
            {
                throw new InvalidDataException($"轴 {i + 1} 监测阈值无效：位置下限须小于上限，最大速度须为正数，所有值须有限。");
            }
        }
    }

    // 每轴阈值是不可变记录，只需复制数组，避免运行中替换数组元素影响本次统计。
    internal AxisMonitoringProfile Copy() => this with { Axes = Axes.ToArray() };
}

internal static class AxisMonitoringSettings
{
    internal static string FilePath => ProgramDataPaths.InProgramDirectory("AxisMonitoringSettings.json");

    internal static (AxisMonitoringProfile? Profile, string? Error) Load(string? path = null)
    {
        try
        {
            path ??= FilePath;
            if (!File.Exists(path))
            {
                return (null, "监测阈值未配置，未统计。");
            }

            string json = File.ReadAllText(path);
            var profile = JsonSerializer.Deserialize<AxisMonitoringProfile>(json);
            if (profile is null)
            {
                throw new InvalidDataException("监测配置为空。");
            }

            profile.Validate();
            return (profile, null);
        }
        catch (Exception ex)
        {
            // 无法加载时不使用默认阈值代替现场配置。
            return (null, "监测配置不可用，未统计：" + ex.Message);
        }
    }

    internal static AxisMonitoringProfile Save(AxisMonitoringThreshold[] axes, LoginUser? user, string? path = null)
    {
        if (user?.IsAdministrator != true)
        {
            throw new UnauthorizedAccessException("仅管理员可以保存运行监测阈值。");
        }

        string version = Guid.NewGuid().ToString("N");
        var profile = new AxisMonitoringProfile(AxisMonitoringProfile.SCHEMA_VERSION, version,
            DateTimeOffset.UtcNow, axes.ToArray());
        profile.Validate();

        // 先写同目录的临时文件，写完后才替换原配置。
        path ??= FilePath;
        string directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(directory);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            string json = JsonSerializer.Serialize(profile, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(temporary, json);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }

        OperationJournal.Record("运行监测配置", $"管理员 {user.UserName} 已保存阈值，版本 {profile.Version}；下次运行生效，不修改 PLC。");
        return profile;
    }
}
