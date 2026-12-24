namespace Page_switching.panel
{
    public partial class IrregularWavePage : UserControl
    {
        public IrregularWavePage()
        {
            InitializeComponent();
            // 默认选择放在页面初始化中，避免设计器保存时丢失。
            irregularModeComboBox.SelectedIndex = 0;
            irregularTheoryComboBox.SelectedIndex = 0;
            irregularSpectrumComboBox.SelectedIndex = 0;
            irregularSegmentComboBox.SelectedIndex = 0;
        }

        // 父页面 waveform.cs 负责选择保存路径和执行计算，生成入口为 IrregularPage_GenerateRequested。
        internal event EventHandler? GenerateRequested;
        internal event EventHandler? OutputBrowseRequested;

        private void GenerateIrregularButton_Click(object? sender, EventArgs e) =>
            GenerateRequested?.Invoke(this, e);

        private void BrowseIrregularOutputButton_Click(object? sender, EventArgs e) =>
            OutputBrowseRequested?.Invoke(this, e);
    }
}
