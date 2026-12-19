using System.Data;

namespace Page_switching;

// 四轴反馈直接绑定 AntdUI 表格；不提供编辑入口，设计器也能显示四条占位行。
public sealed class AxisFeedbackGrid : AntdUI.Table
{
    private const int AXIS_COUNT = 4;

    // 数据由控件自己创建，禁止 Designer 把占位行写入二进制资源。
    [System.ComponentModel.Browsable(false)]
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public DataTable FeedbackRows { get; } = new();

    [System.ComponentModel.Browsable(false)]
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public new object? DataSource
    {
        get => base.DataSource;
        set => base.DataSource = value;
    }

    public AxisFeedbackGrid()
    {
        // 自动页 UpdateAxisRows 按列号写入，C0～C7 的顺序必须与它一致。
        // 总宽度为 98%，剩下的空间留给边距和像素取整，避免出现横向滚动条。
        AddFeedbackColumn("轴", "7%");
        AddFeedbackColumn("位置反馈", "19%", AntdUI.ColumnAlign.Right);
        AddFeedbackColumn("速度反馈", "19%", AntdUI.ColumnAlign.Right);
        AddFeedbackColumn("回零", "10%");
        AddFeedbackColumn("报警", "10%");
        AddFeedbackColumn("负限位", "11%");
        AddFeedbackColumn("正限位", "11%");
        AddFeedbackColumn("原点", "11%");

        AutoSizeColumnsMode = AntdUI.ColumnsMode.Fill;
        DataSource = FeedbackRows;
        ShowTip = true;
        RowHeight = 28;
        RowHeightHeader = 28;
        Gap = 4;
        InitializeRows();
    }

    // 数据列和界面列共用同一个键，便于表格把每个单元格显示在对应列。
    private void AddFeedbackColumn(string title, string width, AntdUI.ColumnAlign alignment = AntdUI.ColumnAlign.Center)
    {
        string key = "C" + FeedbackRows.Columns.Count;
        FeedbackRows.Columns.Add(key, typeof(object));
        var column = new AntdUI.Column(key, title)
        {
            ReadOnly = true,
            Width = width,
            Align = alignment
        };
        Columns.Add(column);
    }

    public void InitializeRows()
    {
        // 页面重复显示时保留已有反馈。首次读取前用占位符，避免把未知值显示成零。
        if (IsDisposed || FeedbackRows.Rows.Count != 0)
        {
            return;
        }

        for (int axis_number = 1; axis_number <= AXIS_COUNT; axis_number++)
        {
            FeedbackRows.Rows.Add(axis_number, "--", "--", "--", "--", "--", "--", "--");
        }

        Refresh();
    }
}
