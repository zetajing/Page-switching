using System.Data;

namespace Page_switching;

internal static class TableColumns
{
    // 数据表和界面使用相同列键；保留 object 类型，兼容各页已有的字符串和数值行。
    internal static void Initialize(AntdUI.Table table, DataTable rows, bool editable, params string[] titles)
    {
        // 标题用于界面和编辑日志。C0、C1…按传入顺序生成，填充数据行时也要遵循这个顺序。
        for (int index = 0; index < titles.Length; index++)
        {
            string key = "C" + index;
            string title = titles[index];
            rows.Columns.Add(key, typeof(object));

            // 标定点表允许编辑，数据管理和波浪分析的结果表只读。
            var column = new AntdUI.Column(key, title)
            {
                Editable = editable,
                ReadOnly = !editable
            };
            table.Columns.Add(column);
        }

        // 列定义完整后再绑定，避免重复生成列。
        table.DataSource = rows;
    }
}
