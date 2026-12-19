namespace Page_switching;

internal static class UiPalette
{
    // 页面背景、侧栏、内容区和边框。
    public static readonly Color Canvas = Color.FromArgb(241, 245, 249);
    public static readonly Color Sidebar = Color.FromArgb(248, 250, 252);
    public static readonly Color Surface = Color.White;
    public static readonly Color Border = Color.FromArgb(203, 213, 225);

    // 正文、次要说明和弱化文字。反馈不可用时可用 Muted 显示占位符。
    public static readonly Color Text = Color.FromArgb(15, 23, 42);
    public static readonly Color SecondaryText = Color.FromArgb(71, 85, 105);
    public static readonly Color Muted = Color.FromArgb(100, 116, 139);

    // 主操作、悬停、选中背景和次要按钮。
    public static readonly Color Primary = Color.FromArgb(29, 78, 216);
    public static readonly Color PrimaryHover = Color.FromArgb(30, 64, 175);
    public static readonly Color Selection = Color.FromArgb(219, 234, 254);
    public static readonly Color SecondaryButton = Color.FromArgb(226, 232, 240);

    // 状态提示色。报警和限位同时出现时的显示优先级由各控件判断。
    public static readonly Color Success = Color.FromArgb(4, 120, 87);
    public static readonly Color Warning = Color.FromArgb(154, 52, 18);
    public static readonly Color Danger = Color.FromArgb(185, 28, 28);
}
