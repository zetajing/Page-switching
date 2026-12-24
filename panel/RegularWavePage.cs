namespace Page_switching.panel
{
    public partial class RegularWavePage : UserControl
    {
        public RegularWavePage()
        {
            InitializeComponent();
            // 默认选择放在页面初始化中，避免设计器保存时丢失。
            regularSegmentComboBox.SelectedIndex = 0;
            regularTheoryComboBox.SelectedIndex = 0;
        }

        // 父页面 waveform.cs 负责选择保存路径和执行计算，生成入口为 RegularPage_GenerateRequested。
        internal event EventHandler? GenerateRequested;
        internal event EventHandler? OutputBrowseRequested;

        private void GenerateRegularButton_Click(object? sender, EventArgs e) =>
            GenerateRequested?.Invoke(this, e);

        private void BrowseRegularOutputButton_Click(object? sender, EventArgs e) =>
            OutputBrowseRequested?.Invoke(this, e);
    }
}
