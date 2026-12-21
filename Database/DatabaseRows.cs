using System.Globalization;

namespace Page_switching;

// 顺序读取文件，最多由写库方缓存一批，不把整场数据放入DataTable。
internal static class DatabaseRows
{
    private const int AXIS_FIELD_COUNT = 16;
    private const int SENSOR_FIELD_COUNT = 5;
    private const int AXIS_EXTRA_COLUMNS = 2;

    internal static IEnumerable<object[]> AxisSamples(Guid monitorId, string path)
    {
        using var reader = new StreamReader(path);
        bool is_header = true;
        long index = 0;
        foreach (var fields in Csv(reader))
        {
            if (is_header)
            {
                if (fields.Length != AXIS_FIELD_COUNT || fields[0] != "ReadCompletedAt")
                {
                    throw new InvalidDataException("轴采样CSV表头不符。");
                }
                is_header = false;
                continue;
            }

            if (fields.Length != AXIS_FIELD_COUNT)
            {
                throw new InvalidDataException("轴采样CSV字段数不符。");
            }

            // 数据库行比 CSV 多两列，依次是监测任务号和从 0 开始的样本序号。
            var row = new object[AXIS_FIELD_COUNT + AXIS_EXTRA_COLUMNS];
            row[0] = monitorId;
            row[1] = index++;
            row[2] = DateTimeOffset.Parse(fields[0], CultureInfo.InvariantCulture);
            row[3] = double.Parse(fields[1], CultureInfo.InvariantCulture);
            row[4] = Integer(fields[2]);       // PLC 心跳
            row[5] = Integer(fields[3]);       // 命令序号
            row[6] = SmallInteger(fields[4]);  // 控制站
            row[7] = Boolean(fields[5]);       // 运行状态
            row[8] = Boolean(fields[6]);       // NC 数据无效标志
            row[9] = fields[7];                // 采样结果

            // 余下八列依次是轴 1～4 的实际位置和速度，缺测值保留为空。
            for (int i = 8; i < fields.Length; i++)
            {
                row[i + 2] = Number(fields[i]);
            }
            yield return row;
        }
    }

    internal static IEnumerable<object[]> SensorSamples(WaveCaptureManifest manifest)
    {
        using var reader = new StreamReader(manifest.CsvPath);
        bool is_header = true;
        long index = 0;
        foreach (var fields in Csv(reader))
        {
            if (is_header)
            {
                if (fields.Length != SENSOR_FIELD_COUNT || fields[0] != "Timestamp")
                {
                    throw new InvalidDataException("传感器CSV表头不符。");
                }
                is_header = false;
                continue;
            }

            if (fields.Length != SENSOR_FIELD_COUNT)
            {
                throw new InvalidDataException("传感器CSV字段数不符。");
            }

            DateTimeOffset timestamp = DateTimeOffset.Parse(
                fields[0], CultureInfo.InvariantCulture);
            int channel = int.Parse(
                fields[1], CultureInfo.InvariantCulture);
            object raw_count = SmallInteger(fields[2]);
            object calibrated_value = Number(fields[3]);
            string calibration_version = fields[4];
            yield return new object[]
            {
                manifest.SessionId, index++, timestamp, channel, raw_count, calibrated_value, calibration_version
            };
        }

        if (index != manifest.SampleCount)
        {
            throw new InvalidDataException("传感器样本数与任务记录不一致，未标记同步成功。");
        }
    }

    // 引号内可能包含逗号和换行，只有引号外的分隔符才能结束字段或记录。
    internal static IEnumerable<string[]> Csv(TextReader reader)
    {
        var fields = new List<string>();
        var field = new System.Text.StringBuilder();
        bool is_quoted = false;
        bool has_record = false;
        while (true)
        {
            int read = reader.Read();
            if (read < 0)
            {
                if (is_quoted)
                {
                    throw new InvalidDataException("CSV引号未闭合。");
                }

                // 最后一条记录可以没有换行符。
                if (has_record)
                {
                    fields.Add(field.ToString());
                    yield return fields.ToArray();
                }
                yield break;
            }

            char character = (char)read;
            has_record = true;
            if (character == '"')
            {
                // 引号内连续两个双引号表示一个普通双引号。
                if (is_quoted && reader.Peek() == '"')
                {
                    reader.Read();
                    field.Append('"');
                }
                else
                {
                    is_quoted = !is_quoted;
                }
                continue;
            }

            if (is_quoted)
            {
                field.Append(character);
                continue;
            }

            if (character == ',')
            {
                fields.Add(field.ToString());
                field.Clear();
                continue;
            }

            if (character != '\r' && character != '\n')
            {
                field.Append(character);
                continue;
            }

            // Windows 的 CRLF 只结束一条记录。
            if (character == '\r' && reader.Peek() == '\n')
            {
                reader.Read();
            }
            fields.Add(field.ToString());
            yield return fields.ToArray();
            fields.Clear();
            field.Clear();
            has_record = false;
        }
    }

    // 空字段与真实的 0、false 分开保存，数据库查询时才能识别缺测。
    private static object Integer(string value)
    {
        return value.Length == 0
            ? DBNull.Value
            : long.Parse(value, CultureInfo.InvariantCulture);
    }

    private static object SmallInteger(string value)
    {
        return value.Length == 0
            ? DBNull.Value
            : int.Parse(value, CultureInfo.InvariantCulture);
    }

    private static object Boolean(string value)
    {
        return value.Length == 0
            ? DBNull.Value
            : bool.Parse(value);
    }

    private static object Number(string value)
    {
        if (value.Length == 0)
        {
            return DBNull.Value;
        }

        double number = double.Parse(
            value, CultureInfo.InvariantCulture);
        return double.IsFinite(number)
            ? number
            : DBNull.Value;
    }
}
