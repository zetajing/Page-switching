namespace Page_switching
{
    partial class Manual
    {
        private Panel pagePanel;

        private System.ComponentModel.IContainer components = null!;
        private TableLayoutPanel axis1FeedbackLayout;
        private AntdUI.Label axis1NegativeLimitLamp;
        private AntdUI.Label axis1OriginLamp;
        private AntdUI.Label axis1HomedLamp;
        private AntdUI.Label axis1EnabledLamp;
        private AntdUI.Label axis1PositiveLimitLamp;
        private TableLayoutPanel axis2FeedbackLayout;
        private AntdUI.Label axis2NegativeLimitLamp;
        private AntdUI.Label axis2OriginLamp;
        private AntdUI.Label axis2HomedLamp;
        private AntdUI.Label axis2EnabledLamp;
        private AntdUI.Label axis2PositiveLimitLamp;
        private TableLayoutPanel axis3FeedbackLayout;
        private AntdUI.Label axis3NegativeLimitLamp;
        private AntdUI.Label axis3OriginLamp;
        private AntdUI.Label axis3HomedLamp;
        private AntdUI.Label axis3EnabledLamp;
        private AntdUI.Label axis3PositiveLimitLamp;
        private TableLayoutPanel axis4FeedbackLayout;
        private AntdUI.Label axis4NegativeLimitLamp;
        private AntdUI.Label axis4OriginLamp;
        private AntdUI.Label axis4HomedLamp;
        private AntdUI.Label axis4EnabledLamp;
        private AntdUI.Label axis4PositiveLimitLamp;
        private TableLayoutPanel rootLayout;
        private Panel headerPanel;
        private AntdUI.Label titleLabel;
        private AntdUI.Label connectionStateLabel;
        private FlowLayoutPanel globalActionsPanel;
        private AntdUI.Button enableAllButton;
        private AntdUI.Button disableAllButton;
        private AntdUI.Button resetAlarmButton;
        private AntdUI.Button homeAllButton;
        private AntdUI.Button stopAllButton;
        private TableLayoutPanel contentLayout;
        private AntdUI.Panel overviewGroup;
        private AntdUI.Label overviewGroupCaption;
        private TableLayoutPanel axisOverviewLayout;
        private AntdUI.Label axisHeaderLabel;
        private AntdUI.Label positionHeaderLabel;
        private AntdUI.Label statusHeaderLabel;
        private AntdUI.Label axis1NameLabel;
        private AntdUI.Label axis2NameLabel;
        private AntdUI.Label axis3NameLabel;
        private AntdUI.Label axis4NameLabel;
        private AntdUI.Label axis1StatusLabel;
        private AntdUI.Label axis2StatusLabel;
        private AntdUI.Label axis3StatusLabel;
        private AntdUI.Label axis4StatusLabel;
        private global::Page_switching.ServoPositionIndicator axis1PositionIndicator;
        private global::Page_switching.ServoPositionIndicator axis2PositionIndicator;
        private global::Page_switching.ServoPositionIndicator axis3PositionIndicator;
        private global::Page_switching.ServoPositionIndicator axis4PositionIndicator;
        private AntdUI.Panel controlGroup;
        private AntdUI.Label controlGroupCaption;
        private TableLayoutPanel controlLayout;
        private AntdUI.Label selectedAxisCaptionLabel;
        private AntdUI.Select axisSelector;
        private AntdUI.Label selectedStatusCaptionLabel;
        private AntdUI.Label selectedStatusLabel;
        private AntdUI.Label selectedActualCaptionLabel;
        private AntdUI.Label selectedActualLabel;
        private AntdUI.Label selectedSpeedCaptionLabel;
        private AntdUI.Label selectedSpeedLabel;
        private AntdUI.Label jogSpeedCaptionLabel;
        private AntdUI.InputNumber jogSpeedInput;
        private AntdUI.Label jogSectionLabel;
        private FlowLayoutPanel jogButtonsPanel;
        private FlowLayoutPanel singleAxisButtonsPanel;
        private AntdUI.Button jogNegativeButton;
        private AntdUI.Button jogPositiveButton;
        private AntdUI.Label singleAxisSectionLabel;
        private AntdUI.Button enableSelectedButton;
        private AntdUI.Button disableSelectedButton;
        private AntdUI.Button resetSelectedButton;
        private AntdUI.Button homeSelectedButton;
        private AntdUI.Label homeOffsetCaptionLabel;
        private TableLayoutPanel homeOffsetEditor;
        private TextBox homeOffsetTextBox;
        private AntdUI.Button saveHomeOffsetButton;
        private AntdUI.Button stopSelectedButton;
        private AntdUI.Label lastJogLabel;
        private AntdUI.Label helperLabel;

        // 释放设计器创建的手动页面组件。
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                components?.Dispose();
            }

            base.Dispose(disposing);
        }

        // 创建设计器中的手动页面控件并绑定事件。
        private void InitializeComponent()
        {
            axis4PositionIndicator = new ServoPositionIndicator();
            axis3PositionIndicator = new ServoPositionIndicator();
            axis2PositionIndicator = new ServoPositionIndicator();
            axis1PositionIndicator = new ServoPositionIndicator();
            pagePanel = new Panel();
            rootLayout = new TableLayoutPanel();
            headerPanel = new Panel();
            connectionStateLabel = new AntdUI.Label();
            titleLabel = new AntdUI.Label();
            globalActionsPanel = new FlowLayoutPanel();
            enableAllButton = new AntdUI.Button();
            disableAllButton = new AntdUI.Button();
            resetAlarmButton = new AntdUI.Button();
            homeAllButton = new AntdUI.Button();
            stopAllButton = new AntdUI.Button();
            contentLayout = new TableLayoutPanel();
            overviewGroup = new AntdUI.Panel();
            axisOverviewLayout = new TableLayoutPanel();
            axisHeaderLabel = new AntdUI.Label();
            positionHeaderLabel = new AntdUI.Label();
            statusHeaderLabel = new AntdUI.Label();
            axis1NameLabel = new AntdUI.Label();
            axis1FeedbackLayout = new TableLayoutPanel();
            axis1NegativeLimitLamp = new AntdUI.Label();
            axis1OriginLamp = new AntdUI.Label();
            axis1HomedLamp = new AntdUI.Label();
            axis1EnabledLamp = new AntdUI.Label();
            axis1PositiveLimitLamp = new AntdUI.Label();
            axis1StatusLabel = new AntdUI.Label();
            axis2NameLabel = new AntdUI.Label();
            axis2FeedbackLayout = new TableLayoutPanel();
            axis2NegativeLimitLamp = new AntdUI.Label();
            axis2OriginLamp = new AntdUI.Label();
            axis2HomedLamp = new AntdUI.Label();
            axis2EnabledLamp = new AntdUI.Label();
            axis2PositiveLimitLamp = new AntdUI.Label();
            axis2StatusLabel = new AntdUI.Label();
            axis3NameLabel = new AntdUI.Label();
            axis3FeedbackLayout = new TableLayoutPanel();
            axis3NegativeLimitLamp = new AntdUI.Label();
            axis3OriginLamp = new AntdUI.Label();
            axis3HomedLamp = new AntdUI.Label();
            axis3EnabledLamp = new AntdUI.Label();
            axis3PositiveLimitLamp = new AntdUI.Label();
            axis3StatusLabel = new AntdUI.Label();
            axis4NameLabel = new AntdUI.Label();
            axis4FeedbackLayout = new TableLayoutPanel();
            axis4NegativeLimitLamp = new AntdUI.Label();
            axis4OriginLamp = new AntdUI.Label();
            axis4HomedLamp = new AntdUI.Label();
            axis4EnabledLamp = new AntdUI.Label();
            axis4PositiveLimitLamp = new AntdUI.Label();
            axis4StatusLabel = new AntdUI.Label();
            overviewGroupCaption = new AntdUI.Label();
            controlGroup = new AntdUI.Panel();
            controlLayout = new TableLayoutPanel();
            selectedAxisCaptionLabel = new AntdUI.Label();
            axisSelector = new AntdUI.Select();
            selectedStatusCaptionLabel = new AntdUI.Label();
            selectedStatusLabel = new AntdUI.Label();
            selectedActualCaptionLabel = new AntdUI.Label();
            selectedActualLabel = new AntdUI.Label();
            selectedSpeedCaptionLabel = new AntdUI.Label();
            selectedSpeedLabel = new AntdUI.Label();
            jogSpeedCaptionLabel = new AntdUI.Label();
            jogSpeedInput = new AntdUI.InputNumber();
            jogSectionLabel = new AntdUI.Label();
            jogButtonsPanel = new FlowLayoutPanel();
            jogNegativeButton = new AntdUI.Button();
            jogPositiveButton = new AntdUI.Button();
            singleAxisSectionLabel = new AntdUI.Label();
            singleAxisButtonsPanel = new FlowLayoutPanel();
            enableSelectedButton = new AntdUI.Button();
            disableSelectedButton = new AntdUI.Button();
            resetSelectedButton = new AntdUI.Button();
            homeSelectedButton = new AntdUI.Button();
            homeOffsetCaptionLabel = new AntdUI.Label();
            homeOffsetEditor = new TableLayoutPanel();
            homeOffsetTextBox = new TextBox();
            saveHomeOffsetButton = new AntdUI.Button();
            stopSelectedButton = new AntdUI.Button();
            lastJogLabel = new AntdUI.Label();
            helperLabel = new AntdUI.Label();
            controlGroupCaption = new AntdUI.Label();
            pagePanel.SuspendLayout();
            rootLayout.SuspendLayout();
            headerPanel.SuspendLayout();
            globalActionsPanel.SuspendLayout();
            contentLayout.SuspendLayout();
            overviewGroup.SuspendLayout();
            axisOverviewLayout.SuspendLayout();
            axis1FeedbackLayout.SuspendLayout();
            axis2FeedbackLayout.SuspendLayout();
            axis3FeedbackLayout.SuspendLayout();
            axis4FeedbackLayout.SuspendLayout();
            controlGroup.SuspendLayout();
            controlLayout.SuspendLayout();
            jogButtonsPanel.SuspendLayout();
            singleAxisButtonsPanel.SuspendLayout();
            SuspendLayout();
            // 
            // axis4PositionIndicator
            // 
            axis4PositionIndicator.ActualPosition = null;
            axis4PositionIndicator.BackColor = Color.White;
            axis4FeedbackLayout.SetColumnSpan(axis4PositionIndicator, 5);
            axis4PositionIndicator.Dock = DockStyle.Fill;
            axis4PositionIndicator.ForeColor = Color.FromArgb(15, 23, 42);
            axis4PositionIndicator.HasAlarm = false;
            axis4PositionIndicator.IsConnected = false;
            axis4PositionIndicator.Location = new Point(2, 10);
            axis4PositionIndicator.Margin = new Padding(2, 10, 2, 10);
            axis4PositionIndicator.MaximumPosition = 20D;
            axis4PositionIndicator.MinimumPosition = -20D;
            axis4PositionIndicator.MinimumSize = new Size(219, 88);
            axis4PositionIndicator.Name = "axis4PositionIndicator";
            axis4PositionIndicator.NegativeLimit = false;
            axis4PositionIndicator.PositiveLimit = false;
            axis4PositionIndicator.Size = new Size(487, 88);
            axis4PositionIndicator.TabIndex = 13;
            axis4PositionIndicator.TabStop = false;
            axis4PositionIndicator.UnitText = "";
            // 
            // axis3PositionIndicator
            // 
            axis3PositionIndicator.ActualPosition = null;
            axis3PositionIndicator.BackColor = Color.White;
            axis3FeedbackLayout.SetColumnSpan(axis3PositionIndicator, 5);
            axis3PositionIndicator.Dock = DockStyle.Fill;
            axis3PositionIndicator.ForeColor = Color.FromArgb(15, 23, 42);
            axis3PositionIndicator.HasAlarm = false;
            axis3PositionIndicator.IsConnected = false;
            axis3PositionIndicator.Location = new Point(2, 10);
            axis3PositionIndicator.Margin = new Padding(2, 10, 2, 10);
            axis3PositionIndicator.MaximumPosition = 20D;
            axis3PositionIndicator.MinimumPosition = -20D;
            axis3PositionIndicator.MinimumSize = new Size(219, 88);
            axis3PositionIndicator.Name = "axis3PositionIndicator";
            axis3PositionIndicator.NegativeLimit = false;
            axis3PositionIndicator.PositiveLimit = false;
            axis3PositionIndicator.Size = new Size(487, 88);
            axis3PositionIndicator.TabIndex = 10;
            axis3PositionIndicator.TabStop = false;
            axis3PositionIndicator.UnitText = "";
            // 
            // axis2PositionIndicator
            // 
            axis2PositionIndicator.ActualPosition = null;
            axis2PositionIndicator.BackColor = Color.White;
            axis2FeedbackLayout.SetColumnSpan(axis2PositionIndicator, 5);
            axis2PositionIndicator.Dock = DockStyle.Fill;
            axis2PositionIndicator.ForeColor = Color.FromArgb(15, 23, 42);
            axis2PositionIndicator.HasAlarm = false;
            axis2PositionIndicator.IsConnected = false;
            axis2PositionIndicator.Location = new Point(2, 10);
            axis2PositionIndicator.Margin = new Padding(2, 10, 2, 10);
            axis2PositionIndicator.MaximumPosition = 20D;
            axis2PositionIndicator.MinimumPosition = -20D;
            axis2PositionIndicator.MinimumSize = new Size(219, 88);
            axis2PositionIndicator.Name = "axis2PositionIndicator";
            axis2PositionIndicator.NegativeLimit = false;
            axis2PositionIndicator.PositiveLimit = false;
            axis2PositionIndicator.Size = new Size(487, 88);
            axis2PositionIndicator.TabIndex = 7;
            axis2PositionIndicator.TabStop = false;
            axis2PositionIndicator.UnitText = "";
            // 
            // axis1PositionIndicator
            // 
            axis1PositionIndicator.ActualPosition = null;
            axis1PositionIndicator.BackColor = Color.White;
            axis1FeedbackLayout.SetColumnSpan(axis1PositionIndicator, 5);
            axis1PositionIndicator.Dock = DockStyle.Fill;
            axis1PositionIndicator.ForeColor = Color.FromArgb(15, 23, 42);
            axis1PositionIndicator.HasAlarm = false;
            axis1PositionIndicator.IsConnected = false;
            axis1PositionIndicator.Location = new Point(2, 10);
            axis1PositionIndicator.Margin = new Padding(2, 10, 2, 10);
            axis1PositionIndicator.MaximumPosition = 20D;
            axis1PositionIndicator.MinimumPosition = -20D;
            axis1PositionIndicator.MinimumSize = new Size(219, 88);
            axis1PositionIndicator.Name = "axis1PositionIndicator";
            axis1PositionIndicator.NegativeLimit = false;
            axis1PositionIndicator.PositiveLimit = false;
            axis1PositionIndicator.Size = new Size(487, 88);
            axis1PositionIndicator.TabIndex = 4;
            axis1PositionIndicator.TabStop = false;
            axis1PositionIndicator.UnitText = "";
            // 
            // pagePanel
            // 
            pagePanel.Controls.Add(rootLayout);
            pagePanel.Dock = DockStyle.Fill;
            pagePanel.Location = new Point(0, 0);
            pagePanel.Margin = new Padding(2);
            pagePanel.MinimumSize = new Size(1080, 760);
            pagePanel.Name = "pagePanel";
            pagePanel.Size = new Size(1232, 780);
            pagePanel.TabIndex = 0;
            // 
            // rootLayout
            // 
            rootLayout.BackColor = Color.FromArgb(241, 245, 249);
            rootLayout.ColumnCount = 1;
            rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            rootLayout.Controls.Add(headerPanel, 0, 0);
            rootLayout.Controls.Add(globalActionsPanel, 0, 1);
            rootLayout.Controls.Add(contentLayout, 0, 2);
            rootLayout.Dock = DockStyle.Fill;
            rootLayout.Location = new Point(0, 0);
            rootLayout.Margin = new Padding(2);
            rootLayout.Name = "rootLayout";
            rootLayout.Padding = new Padding(20);
            rootLayout.RowCount = 3;
            rootLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52F));
            rootLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76F));
            rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            rootLayout.Size = new Size(1232, 780);
            rootLayout.TabIndex = 0;
            // 
            // headerPanel
            // 
            headerPanel.BackColor = Color.FromArgb(241, 245, 249);
            headerPanel.Controls.Add(connectionStateLabel);
            headerPanel.Controls.Add(titleLabel);
            headerPanel.Dock = DockStyle.Fill;
            headerPanel.Location = new Point(22, 22);
            headerPanel.Margin = new Padding(2);
            headerPanel.Name = "headerPanel";
            headerPanel.Padding = new Padding(12, 0, 12, 0);
            headerPanel.Size = new Size(1188, 56);
            headerPanel.TabIndex = 0;
            // 
            // connectionStateLabel
            // 
            connectionStateLabel.Dock = DockStyle.Right;
            connectionStateLabel.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            connectionStateLabel.ForeColor = Color.FromArgb(185, 28, 28);
            connectionStateLabel.Location = new Point(1021, 0);
            connectionStateLabel.Margin = new Padding(2, 0, 2, 0);
            connectionStateLabel.Name = "connectionStateLabel";
            connectionStateLabel.Size = new Size(155, 56);
            connectionStateLabel.TabIndex = 1;
            connectionStateLabel.Text = "ADS 未连接";
            connectionStateLabel.TextAlign = ContentAlignment.MiddleRight;
            // 
            // titleLabel
            // 
            titleLabel.Dock = DockStyle.Left;
            titleLabel.Font = new Font("Microsoft YaHei UI", 16F, FontStyle.Bold);
            titleLabel.ForeColor = Color.FromArgb(15, 23, 42);
            titleLabel.Location = new Point(12, 0);
            titleLabel.Margin = new Padding(2, 0, 2, 0);
            titleLabel.Name = "titleLabel";
            titleLabel.Size = new Size(292, 56);
            titleLabel.TabIndex = 0;
            titleLabel.Text = "造波板轴 · 手动控制";
            // 
            // globalActionsPanel
            // 
            globalActionsPanel.AutoSize = true;
            globalActionsPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            globalActionsPanel.Controls.Add(enableAllButton);
            globalActionsPanel.Controls.Add(disableAllButton);
            globalActionsPanel.Controls.Add(resetAlarmButton);
            globalActionsPanel.Controls.Add(homeAllButton);
            globalActionsPanel.Controls.Add(stopAllButton);
            globalActionsPanel.Location = new Point(20, 92);
            globalActionsPanel.Margin = new Padding(0, 12, 0, 0);
            globalActionsPanel.Name = "globalActionsPanel";
            globalActionsPanel.Size = new Size(998, 64);
            globalActionsPanel.TabIndex = 1;
            globalActionsPanel.WrapContents = false;
            // 
            // enableAllButton
            // 
            enableAllButton.BackColor = Color.FromArgb(4, 120, 87);
            enableAllButton.Cursor = Cursors.Hand;
            enableAllButton.DefaultBack = Color.FromArgb(4, 120, 87);
            enableAllButton.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            enableAllButton.ForeColor = Color.White;
            enableAllButton.Location = new Point(0, 0);
            enableAllButton.Margin = new Padding(0, 0, 12, 0);
            enableAllButton.Name = "enableAllButton";
            enableAllButton.Size = new Size(190, 64);
            enableAllButton.TabIndex = 0;
            enableAllButton.Text = "全部使能";
            enableAllButton.Click += EnableAllButton_Click;
            // 
            // disableAllButton
            // 
            disableAllButton.BackColor = Color.FromArgb(248, 250, 252);
            disableAllButton.BorderWidth = 1F;
            disableAllButton.Cursor = Cursors.Hand;
            disableAllButton.DefaultBack = Color.FromArgb(248, 250, 252);
            disableAllButton.DefaultBorderColor = Color.FromArgb(203, 213, 225);
            disableAllButton.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            disableAllButton.ForeColor = Color.FromArgb(71, 85, 105);
            disableAllButton.Location = new Point(202, 0);
            disableAllButton.Margin = new Padding(0, 0, 12, 0);
            disableAllButton.Name = "disableAllButton";
            disableAllButton.Size = new Size(190, 64);
            disableAllButton.TabIndex = 1;
            disableAllButton.Text = "取消使能";
            disableAllButton.Click += DisableAllButton_Click;
            // 
            // resetAlarmButton
            // 
            resetAlarmButton.BackColor = Color.FromArgb(255, 247, 237);
            resetAlarmButton.BorderWidth = 1F;
            resetAlarmButton.Cursor = Cursors.Hand;
            resetAlarmButton.DefaultBack = Color.FromArgb(255, 247, 237);
            resetAlarmButton.DefaultBorderColor = Color.FromArgb(254, 215, 170);
            resetAlarmButton.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            resetAlarmButton.ForeColor = Color.FromArgb(154, 52, 18);
            resetAlarmButton.Location = new Point(404, 0);
            resetAlarmButton.Margin = new Padding(0, 0, 12, 0);
            resetAlarmButton.Name = "resetAlarmButton";
            resetAlarmButton.Size = new Size(190, 64);
            resetAlarmButton.TabIndex = 2;
            resetAlarmButton.Text = "全部复位报警";
            resetAlarmButton.Click += ResetAlarmButton_Click;
            // 
            // homeAllButton
            // 
            homeAllButton.BackColor = Color.FromArgb(248, 250, 252);
            homeAllButton.BackHover = Color.FromArgb(226, 232, 240);
            homeAllButton.BorderWidth = 1F;
            homeAllButton.Cursor = Cursors.Hand;
            homeAllButton.DefaultBack = Color.FromArgb(248, 250, 252);
            homeAllButton.DefaultBorderColor = Color.FromArgb(203, 213, 225);
            homeAllButton.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            homeAllButton.ForeColor = Color.FromArgb(15, 23, 42);
            homeAllButton.Location = new Point(606, 0);
            homeAllButton.Margin = new Padding(0, 0, 12, 0);
            homeAllButton.Name = "homeAllButton";
            homeAllButton.Size = new Size(190, 64);
            homeAllButton.TabIndex = 3;
            homeAllButton.Text = "全部回零";
            homeAllButton.Click += HomeAllButton_Click;
            // 
            // stopAllButton
            // 
            stopAllButton.BackColor = Color.FromArgb(185, 28, 28);
            stopAllButton.Cursor = Cursors.Hand;
            stopAllButton.DefaultBack = Color.FromArgb(185, 28, 28);
            stopAllButton.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            stopAllButton.ForeColor = Color.White;
            stopAllButton.Location = new Point(808, 0);
            stopAllButton.Margin = new Padding(0);
            stopAllButton.Name = "stopAllButton";
            stopAllButton.Size = new Size(190, 64);
            stopAllButton.TabIndex = 4;
            stopAllButton.Text = "全部停止";
            stopAllButton.Click += StopAllButton_Click;
            // 
            // contentLayout
            // 
            contentLayout.ColumnCount = 2;
            contentLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58F));
            contentLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42F));
            contentLayout.Controls.Add(overviewGroup, 0, 0);
            contentLayout.Controls.Add(controlGroup, 1, 0);
            contentLayout.Dock = DockStyle.Fill;
            contentLayout.Location = new Point(22, 170);
            contentLayout.Margin = new Padding(2);
            contentLayout.MinimumSize = new Size(1025, 525);
            contentLayout.Name = "contentLayout";
            contentLayout.RowCount = 1;
            contentLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            contentLayout.Size = new Size(1188, 588);
            contentLayout.TabIndex = 2;
            // 
            // overviewGroup
            // 
            overviewGroup.BackColor = Color.White;
            overviewGroup.BorderColor = Color.FromArgb(203, 213, 225);
            overviewGroup.BorderWidth = 1F;
            overviewGroup.Controls.Add(axisOverviewLayout);
            overviewGroup.Controls.Add(overviewGroupCaption);
            overviewGroup.Dock = DockStyle.Fill;
            overviewGroup.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            overviewGroup.ForeColor = Color.FromArgb(15, 23, 42);
            overviewGroup.Location = new Point(2, 2);
            overviewGroup.Margin = new Padding(2);
            overviewGroup.Name = "overviewGroup";
            overviewGroup.Padding = new Padding(10, 40, 10, 10);
            overviewGroup.Size = new Size(685, 584);
            overviewGroup.TabIndex = 0;
            // 
            // axisOverviewLayout
            // 
            axisOverviewLayout.BackColor = Color.White;
            axisOverviewLayout.ColumnCount = 3;
            axisOverviewLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 72F));
            axisOverviewLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            axisOverviewLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 98F));
            axisOverviewLayout.Controls.Add(axisHeaderLabel, 0, 0);
            axisOverviewLayout.Controls.Add(positionHeaderLabel, 1, 0);
            axisOverviewLayout.Controls.Add(statusHeaderLabel, 2, 0);
            axisOverviewLayout.Controls.Add(axis1NameLabel, 0, 1);
            axisOverviewLayout.Controls.Add(axis1FeedbackLayout, 1, 1);
            axisOverviewLayout.Controls.Add(axis1StatusLabel, 2, 1);
            axisOverviewLayout.Controls.Add(axis2NameLabel, 0, 2);
            axisOverviewLayout.Controls.Add(axis2FeedbackLayout, 1, 2);
            axisOverviewLayout.Controls.Add(axis2StatusLabel, 2, 2);
            axisOverviewLayout.Controls.Add(axis3NameLabel, 0, 3);
            axisOverviewLayout.Controls.Add(axis3FeedbackLayout, 1, 3);
            axisOverviewLayout.Controls.Add(axis3StatusLabel, 2, 3);
            axisOverviewLayout.Controls.Add(axis4NameLabel, 0, 4);
            axisOverviewLayout.Controls.Add(axis4FeedbackLayout, 1, 4);
            axisOverviewLayout.Controls.Add(axis4StatusLabel, 2, 4);
            axisOverviewLayout.Dock = DockStyle.Fill;
            axisOverviewLayout.Location = new Point(12, 42);
            axisOverviewLayout.Margin = new Padding(2);
            axisOverviewLayout.Name = "axisOverviewLayout";
            axisOverviewLayout.RowCount = 5;
            axisOverviewLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F));
            axisOverviewLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 25F));
            axisOverviewLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 25F));
            axisOverviewLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 25F));
            axisOverviewLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 25F));
            axisOverviewLayout.Size = new Size(661, 530);
            axisOverviewLayout.TabIndex = 0;
            // 
            // axisHeaderLabel
            // 
            axisHeaderLabel.Dock = DockStyle.Fill;
            axisHeaderLabel.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            axisHeaderLabel.ForeColor = Color.FromArgb(71, 85, 105);
            axisHeaderLabel.Location = new Point(2, 0);
            axisHeaderLabel.Margin = new Padding(2, 0, 2, 0);
            axisHeaderLabel.Name = "axisHeaderLabel";
            axisHeaderLabel.Size = new Size(68, 32);
            axisHeaderLabel.TabIndex = 0;
            axisHeaderLabel.Text = "轴号";
            axisHeaderLabel.TextAlign = ContentAlignment.MiddleCenter;
            // 
            // positionHeaderLabel
            // 
            positionHeaderLabel.Dock = DockStyle.Fill;
            positionHeaderLabel.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            positionHeaderLabel.ForeColor = Color.FromArgb(71, 85, 105);
            positionHeaderLabel.Location = new Point(74, 0);
            positionHeaderLabel.Margin = new Padding(2, 0, 2, 0);
            positionHeaderLabel.Name = "positionHeaderLabel";
            positionHeaderLabel.Size = new Size(487, 32);
            positionHeaderLabel.TabIndex = 1;
            positionHeaderLabel.Text = "当前位置";
            positionHeaderLabel.TextAlign = ContentAlignment.MiddleCenter;
            // 
            // statusHeaderLabel
            // 
            statusHeaderLabel.Dock = DockStyle.Fill;
            statusHeaderLabel.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            statusHeaderLabel.ForeColor = Color.FromArgb(71, 85, 105);
            statusHeaderLabel.Location = new Point(565, 0);
            statusHeaderLabel.Margin = new Padding(2, 0, 2, 0);
            statusHeaderLabel.Name = "statusHeaderLabel";
            statusHeaderLabel.Size = new Size(94, 32);
            statusHeaderLabel.TabIndex = 2;
            statusHeaderLabel.Text = "状态";
            statusHeaderLabel.TextAlign = ContentAlignment.MiddleCenter;
            // 
            // axis1NameLabel
            // 
            axis1NameLabel.Dock = DockStyle.Fill;
            axis1NameLabel.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            axis1NameLabel.ForeColor = Color.FromArgb(15, 23, 42);
            axis1NameLabel.Location = new Point(2, 32);
            axis1NameLabel.Margin = new Padding(2, 0, 2, 0);
            axis1NameLabel.Name = "axis1NameLabel";
            axis1NameLabel.Size = new Size(68, 124);
            axis1NameLabel.TabIndex = 3;
            axis1NameLabel.Text = "轴 1";
            axis1NameLabel.TextAlign = ContentAlignment.MiddleCenter;
            // 
            // axis1FeedbackLayout
            // 
            axis1FeedbackLayout.ColumnCount = 5;
            axis1FeedbackLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            axis1FeedbackLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            axis1FeedbackLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            axis1FeedbackLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            axis1FeedbackLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            axis1FeedbackLayout.Controls.Add(axis1NegativeLimitLamp, 0, 1);
            axis1FeedbackLayout.Controls.Add(axis1OriginLamp, 1, 1);
            axis1FeedbackLayout.Controls.Add(axis1PositiveLimitLamp, 2, 1);
            axis1FeedbackLayout.Controls.Add(axis1PositionIndicator, 0, 0);
            axis1FeedbackLayout.Controls.Add(axis1HomedLamp, 3, 1);
            axis1FeedbackLayout.Controls.Add(axis1EnabledLamp, 4, 1);
            axis1FeedbackLayout.Dock = DockStyle.Fill;
            axis1FeedbackLayout.Location = new Point(72, 32);
            axis1FeedbackLayout.Margin = new Padding(0);
            axis1FeedbackLayout.Name = "axis1FeedbackLayout";
            axis1FeedbackLayout.RowCount = 2;
            axis1FeedbackLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            axis1FeedbackLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            axis1FeedbackLayout.Size = new Size(491, 124);
            axis1FeedbackLayout.TabIndex = 4;
            // 
            // axis1NegativeLimitLamp
            // 
            axis1NegativeLimitLamp.BackColor = Color.FromArgb(241, 245, 249);
            axis1NegativeLimitLamp.Dock = DockStyle.Fill;
            axis1NegativeLimitLamp.Font = new Font("Microsoft YaHei UI", 8F);
            axis1NegativeLimitLamp.ForeColor = Color.FromArgb(100, 116, 139);
            axis1NegativeLimitLamp.Location = new Point(2, 96);
            axis1NegativeLimitLamp.Margin = new Padding(2);
            axis1NegativeLimitLamp.Name = "axis1NegativeLimitLamp";
            axis1NegativeLimitLamp.Size = new Size(94, 26);
            axis1NegativeLimitLamp.TabIndex = 5;
            axis1NegativeLimitLamp.Text = "● 负限位 --";
            axis1NegativeLimitLamp.TextAlign = ContentAlignment.MiddleCenter;
            // 
            // axis1OriginLamp
            // 
            axis1OriginLamp.BackColor = Color.FromArgb(241, 245, 249);
            axis1OriginLamp.Dock = DockStyle.Fill;
            axis1OriginLamp.Font = new Font("Microsoft YaHei UI", 8F);
            axis1OriginLamp.ForeColor = Color.FromArgb(100, 116, 139);
            axis1OriginLamp.Location = new Point(100, 96);
            axis1OriginLamp.Margin = new Padding(2);
            axis1OriginLamp.Name = "axis1OriginLamp";
            axis1OriginLamp.Size = new Size(94, 26);
            axis1OriginLamp.TabIndex = 6;
            axis1OriginLamp.Text = "● 原点 --";
            axis1OriginLamp.TextAlign = ContentAlignment.MiddleCenter;
            // 
            // axis1HomedLamp
            //
            axis1HomedLamp.BackColor = Color.FromArgb(241, 245, 249);
            axis1HomedLamp.Dock = DockStyle.Fill;
            axis1HomedLamp.Font = new Font("Microsoft YaHei UI", 8F);
            axis1HomedLamp.ForeColor = Color.FromArgb(100, 116, 139);
            axis1HomedLamp.Location = new Point(296, 96);
            axis1HomedLamp.Margin = new Padding(2);
            axis1HomedLamp.Name = "axis1HomedLamp";
            axis1HomedLamp.Size = new Size(94, 26);
            axis1HomedLamp.TabIndex = 8;
            axis1HomedLamp.Text = "○ 已回原 --";
            axis1HomedLamp.TextAlign = ContentAlignment.MiddleCenter;
            //
            // axis1EnabledLamp
            //
            axis1EnabledLamp.BackColor = Color.FromArgb(241, 245, 249);
            axis1EnabledLamp.Dock = DockStyle.Fill;
            axis1EnabledLamp.Font = new Font("Microsoft YaHei UI", 8F);
            axis1EnabledLamp.ForeColor = Color.FromArgb(100, 116, 139);
            axis1EnabledLamp.Location = new Point(394, 96);
            axis1EnabledLamp.Margin = new Padding(2);
            axis1EnabledLamp.Name = "axis1EnabledLamp";
            axis1EnabledLamp.Size = new Size(94, 26);
            axis1EnabledLamp.TabIndex = 9;
            axis1EnabledLamp.Text = "○ 已使能 --";
            axis1EnabledLamp.TextAlign = ContentAlignment.MiddleCenter;
            //
            // axis1PositiveLimitLamp
            // 
            axis1PositiveLimitLamp.BackColor = Color.FromArgb(241, 245, 249);
            axis1PositiveLimitLamp.Dock = DockStyle.Fill;
            axis1PositiveLimitLamp.Font = new Font("Microsoft YaHei UI", 8F);
            axis1PositiveLimitLamp.ForeColor = Color.FromArgb(100, 116, 139);
            axis1PositiveLimitLamp.Location = new Point(198, 96);
            axis1PositiveLimitLamp.Margin = new Padding(2);
            axis1PositiveLimitLamp.Name = "axis1PositiveLimitLamp";
            axis1PositiveLimitLamp.Size = new Size(94, 26);
            axis1PositiveLimitLamp.TabIndex = 7;
            axis1PositiveLimitLamp.Text = "● 正限位 --";
            axis1PositiveLimitLamp.TextAlign = ContentAlignment.MiddleCenter;
            // 
            // axis1StatusLabel
            // 
            axis1StatusLabel.Dock = DockStyle.Fill;
            axis1StatusLabel.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            axis1StatusLabel.ForeColor = Color.FromArgb(100, 116, 139);
            axis1StatusLabel.Location = new Point(565, 32);
            axis1StatusLabel.Margin = new Padding(2, 0, 2, 0);
            axis1StatusLabel.Name = "axis1StatusLabel";
            axis1StatusLabel.Size = new Size(94, 124);
            axis1StatusLabel.TabIndex = 5;
            axis1StatusLabel.Text = "未连接";
            axis1StatusLabel.TextAlign = ContentAlignment.MiddleCenter;
            // 
            // axis2NameLabel
            // 
            axis2NameLabel.Dock = DockStyle.Fill;
            axis2NameLabel.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            axis2NameLabel.ForeColor = Color.FromArgb(15, 23, 42);
            axis2NameLabel.Location = new Point(2, 156);
            axis2NameLabel.Margin = new Padding(2, 0, 2, 0);
            axis2NameLabel.Name = "axis2NameLabel";
            axis2NameLabel.Size = new Size(68, 124);
            axis2NameLabel.TabIndex = 6;
            axis2NameLabel.Text = "轴 2";
            axis2NameLabel.TextAlign = ContentAlignment.MiddleCenter;
            // 
            // axis2FeedbackLayout
            // 
            axis2FeedbackLayout.ColumnCount = 5;
            axis2FeedbackLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            axis2FeedbackLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            axis2FeedbackLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            axis2FeedbackLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            axis2FeedbackLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            axis2FeedbackLayout.Controls.Add(axis2NegativeLimitLamp, 0, 1);
            axis2FeedbackLayout.Controls.Add(axis2OriginLamp, 1, 1);
            axis2FeedbackLayout.Controls.Add(axis2PositiveLimitLamp, 2, 1);
            axis2FeedbackLayout.Controls.Add(axis2PositionIndicator, 0, 0);
            axis2FeedbackLayout.Controls.Add(axis2HomedLamp, 3, 1);
            axis2FeedbackLayout.Controls.Add(axis2EnabledLamp, 4, 1);
            axis2FeedbackLayout.Dock = DockStyle.Fill;
            axis2FeedbackLayout.Location = new Point(72, 156);
            axis2FeedbackLayout.Margin = new Padding(0);
            axis2FeedbackLayout.Name = "axis2FeedbackLayout";
            axis2FeedbackLayout.RowCount = 2;
            axis2FeedbackLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            axis2FeedbackLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            axis2FeedbackLayout.Size = new Size(491, 124);
            axis2FeedbackLayout.TabIndex = 7;
            // 
            // axis2NegativeLimitLamp
            // 
            axis2NegativeLimitLamp.BackColor = Color.FromArgb(241, 245, 249);
            axis2NegativeLimitLamp.Dock = DockStyle.Fill;
            axis2NegativeLimitLamp.Font = new Font("Microsoft YaHei UI", 8F);
            axis2NegativeLimitLamp.ForeColor = Color.FromArgb(100, 116, 139);
            axis2NegativeLimitLamp.Location = new Point(2, 96);
            axis2NegativeLimitLamp.Margin = new Padding(2);
            axis2NegativeLimitLamp.Name = "axis2NegativeLimitLamp";
            axis2NegativeLimitLamp.Size = new Size(94, 26);
            axis2NegativeLimitLamp.TabIndex = 8;
            axis2NegativeLimitLamp.Text = "● 负限位 --";
            axis2NegativeLimitLamp.TextAlign = ContentAlignment.MiddleCenter;
            // 
            // axis2OriginLamp
            // 
            axis2OriginLamp.BackColor = Color.FromArgb(241, 245, 249);
            axis2OriginLamp.Dock = DockStyle.Fill;
            axis2OriginLamp.Font = new Font("Microsoft YaHei UI", 8F);
            axis2OriginLamp.ForeColor = Color.FromArgb(100, 116, 139);
            axis2OriginLamp.Location = new Point(100, 96);
            axis2OriginLamp.Margin = new Padding(2);
            axis2OriginLamp.Name = "axis2OriginLamp";
            axis2OriginLamp.Size = new Size(94, 26);
            axis2OriginLamp.TabIndex = 9;
            axis2OriginLamp.Text = "● 原点 --";
            axis2OriginLamp.TextAlign = ContentAlignment.MiddleCenter;
            // 
            // axis2HomedLamp
            //
            axis2HomedLamp.BackColor = Color.FromArgb(241, 245, 249);
            axis2HomedLamp.Dock = DockStyle.Fill;
            axis2HomedLamp.Font = new Font("Microsoft YaHei UI", 8F);
            axis2HomedLamp.ForeColor = Color.FromArgb(100, 116, 139);
            axis2HomedLamp.Location = new Point(296, 96);
            axis2HomedLamp.Margin = new Padding(2);
            axis2HomedLamp.Name = "axis2HomedLamp";
            axis2HomedLamp.Size = new Size(94, 26);
            axis2HomedLamp.TabIndex = 11;
            axis2HomedLamp.Text = "○ 已回原 --";
            axis2HomedLamp.TextAlign = ContentAlignment.MiddleCenter;
            //
            // axis2EnabledLamp
            //
            axis2EnabledLamp.BackColor = Color.FromArgb(241, 245, 249);
            axis2EnabledLamp.Dock = DockStyle.Fill;
            axis2EnabledLamp.Font = new Font("Microsoft YaHei UI", 8F);
            axis2EnabledLamp.ForeColor = Color.FromArgb(100, 116, 139);
            axis2EnabledLamp.Location = new Point(394, 96);
            axis2EnabledLamp.Margin = new Padding(2);
            axis2EnabledLamp.Name = "axis2EnabledLamp";
            axis2EnabledLamp.Size = new Size(94, 26);
            axis2EnabledLamp.TabIndex = 12;
            axis2EnabledLamp.Text = "○ 已使能 --";
            axis2EnabledLamp.TextAlign = ContentAlignment.MiddleCenter;
            //
            // axis2PositiveLimitLamp
            // 
            axis2PositiveLimitLamp.BackColor = Color.FromArgb(241, 245, 249);
            axis2PositiveLimitLamp.Dock = DockStyle.Fill;
            axis2PositiveLimitLamp.Font = new Font("Microsoft YaHei UI", 8F);
            axis2PositiveLimitLamp.ForeColor = Color.FromArgb(100, 116, 139);
            axis2PositiveLimitLamp.Location = new Point(198, 96);
            axis2PositiveLimitLamp.Margin = new Padding(2);
            axis2PositiveLimitLamp.Name = "axis2PositiveLimitLamp";
            axis2PositiveLimitLamp.Size = new Size(94, 26);
            axis2PositiveLimitLamp.TabIndex = 10;
            axis2PositiveLimitLamp.Text = "● 正限位 --";
            axis2PositiveLimitLamp.TextAlign = ContentAlignment.MiddleCenter;
            // 
            // axis2StatusLabel
            // 
            axis2StatusLabel.Dock = DockStyle.Fill;
            axis2StatusLabel.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            axis2StatusLabel.ForeColor = Color.FromArgb(100, 116, 139);
            axis2StatusLabel.Location = new Point(565, 156);
            axis2StatusLabel.Margin = new Padding(2, 0, 2, 0);
            axis2StatusLabel.Name = "axis2StatusLabel";
            axis2StatusLabel.Size = new Size(94, 124);
            axis2StatusLabel.TabIndex = 8;
            axis2StatusLabel.Text = "未连接";
            axis2StatusLabel.TextAlign = ContentAlignment.MiddleCenter;
            // 
            // axis3NameLabel
            // 
            axis3NameLabel.Dock = DockStyle.Fill;
            axis3NameLabel.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            axis3NameLabel.ForeColor = Color.FromArgb(15, 23, 42);
            axis3NameLabel.Location = new Point(2, 280);
            axis3NameLabel.Margin = new Padding(2, 0, 2, 0);
            axis3NameLabel.Name = "axis3NameLabel";
            axis3NameLabel.Size = new Size(68, 124);
            axis3NameLabel.TabIndex = 9;
            axis3NameLabel.Text = "轴 3";
            axis3NameLabel.TextAlign = ContentAlignment.MiddleCenter;
            // 
            // axis3FeedbackLayout
            // 
            axis3FeedbackLayout.ColumnCount = 5;
            axis3FeedbackLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            axis3FeedbackLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            axis3FeedbackLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            axis3FeedbackLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            axis3FeedbackLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            axis3FeedbackLayout.Controls.Add(axis3NegativeLimitLamp, 0, 1);
            axis3FeedbackLayout.Controls.Add(axis3OriginLamp, 1, 1);
            axis3FeedbackLayout.Controls.Add(axis3PositiveLimitLamp, 2, 1);
            axis3FeedbackLayout.Controls.Add(axis3PositionIndicator, 0, 0);
            axis3FeedbackLayout.Controls.Add(axis3HomedLamp, 3, 1);
            axis3FeedbackLayout.Controls.Add(axis3EnabledLamp, 4, 1);
            axis3FeedbackLayout.Dock = DockStyle.Fill;
            axis3FeedbackLayout.Location = new Point(72, 280);
            axis3FeedbackLayout.Margin = new Padding(0);
            axis3FeedbackLayout.Name = "axis3FeedbackLayout";
            axis3FeedbackLayout.RowCount = 2;
            axis3FeedbackLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            axis3FeedbackLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            axis3FeedbackLayout.Size = new Size(491, 124);
            axis3FeedbackLayout.TabIndex = 10;
            // 
            // axis3NegativeLimitLamp
            // 
            axis3NegativeLimitLamp.BackColor = Color.FromArgb(241, 245, 249);
            axis3NegativeLimitLamp.Dock = DockStyle.Fill;
            axis3NegativeLimitLamp.Font = new Font("Microsoft YaHei UI", 8F);
            axis3NegativeLimitLamp.ForeColor = Color.FromArgb(100, 116, 139);
            axis3NegativeLimitLamp.Location = new Point(2, 96);
            axis3NegativeLimitLamp.Margin = new Padding(2);
            axis3NegativeLimitLamp.Name = "axis3NegativeLimitLamp";
            axis3NegativeLimitLamp.Size = new Size(94, 26);
            axis3NegativeLimitLamp.TabIndex = 11;
            axis3NegativeLimitLamp.Text = "● 负限位 --";
            axis3NegativeLimitLamp.TextAlign = ContentAlignment.MiddleCenter;
            // 
            // axis3OriginLamp
            // 
            axis3OriginLamp.BackColor = Color.FromArgb(241, 245, 249);
            axis3OriginLamp.Dock = DockStyle.Fill;
            axis3OriginLamp.Font = new Font("Microsoft YaHei UI", 8F);
            axis3OriginLamp.ForeColor = Color.FromArgb(100, 116, 139);
            axis3OriginLamp.Location = new Point(100, 96);
            axis3OriginLamp.Margin = new Padding(2);
            axis3OriginLamp.Name = "axis3OriginLamp";
            axis3OriginLamp.Size = new Size(94, 26);
            axis3OriginLamp.TabIndex = 12;
            axis3OriginLamp.Text = "● 原点 --";
            axis3OriginLamp.TextAlign = ContentAlignment.MiddleCenter;
            // 
            // axis3HomedLamp
            //
            axis3HomedLamp.BackColor = Color.FromArgb(241, 245, 249);
            axis3HomedLamp.Dock = DockStyle.Fill;
            axis3HomedLamp.Font = new Font("Microsoft YaHei UI", 8F);
            axis3HomedLamp.ForeColor = Color.FromArgb(100, 116, 139);
            axis3HomedLamp.Location = new Point(296, 96);
            axis3HomedLamp.Margin = new Padding(2);
            axis3HomedLamp.Name = "axis3HomedLamp";
            axis3HomedLamp.Size = new Size(94, 26);
            axis3HomedLamp.TabIndex = 14;
            axis3HomedLamp.Text = "○ 已回原 --";
            axis3HomedLamp.TextAlign = ContentAlignment.MiddleCenter;
            //
            // axis3EnabledLamp
            //
            axis3EnabledLamp.BackColor = Color.FromArgb(241, 245, 249);
            axis3EnabledLamp.Dock = DockStyle.Fill;
            axis3EnabledLamp.Font = new Font("Microsoft YaHei UI", 8F);
            axis3EnabledLamp.ForeColor = Color.FromArgb(100, 116, 139);
            axis3EnabledLamp.Location = new Point(394, 96);
            axis3EnabledLamp.Margin = new Padding(2);
            axis3EnabledLamp.Name = "axis3EnabledLamp";
            axis3EnabledLamp.Size = new Size(94, 26);
            axis3EnabledLamp.TabIndex = 15;
            axis3EnabledLamp.Text = "○ 已使能 --";
            axis3EnabledLamp.TextAlign = ContentAlignment.MiddleCenter;
            //
            // axis3PositiveLimitLamp
            // 
            axis3PositiveLimitLamp.BackColor = Color.FromArgb(241, 245, 249);
            axis3PositiveLimitLamp.Dock = DockStyle.Fill;
            axis3PositiveLimitLamp.Font = new Font("Microsoft YaHei UI", 8F);
            axis3PositiveLimitLamp.ForeColor = Color.FromArgb(100, 116, 139);
            axis3PositiveLimitLamp.Location = new Point(198, 96);
            axis3PositiveLimitLamp.Margin = new Padding(2);
            axis3PositiveLimitLamp.Name = "axis3PositiveLimitLamp";
            axis3PositiveLimitLamp.Size = new Size(94, 26);
            axis3PositiveLimitLamp.TabIndex = 13;
            axis3PositiveLimitLamp.Text = "● 正限位 --";
            axis3PositiveLimitLamp.TextAlign = ContentAlignment.MiddleCenter;
            // 
            // axis3StatusLabel
            // 
            axis3StatusLabel.Dock = DockStyle.Fill;
            axis3StatusLabel.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            axis3StatusLabel.ForeColor = Color.FromArgb(100, 116, 139);
            axis3StatusLabel.Location = new Point(565, 280);
            axis3StatusLabel.Margin = new Padding(2, 0, 2, 0);
            axis3StatusLabel.Name = "axis3StatusLabel";
            axis3StatusLabel.Size = new Size(94, 124);
            axis3StatusLabel.TabIndex = 11;
            axis3StatusLabel.Text = "未连接";
            axis3StatusLabel.TextAlign = ContentAlignment.MiddleCenter;
            // 
            // axis4NameLabel
            // 
            axis4NameLabel.Dock = DockStyle.Fill;
            axis4NameLabel.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            axis4NameLabel.ForeColor = Color.FromArgb(15, 23, 42);
            axis4NameLabel.Location = new Point(2, 404);
            axis4NameLabel.Margin = new Padding(2, 0, 2, 0);
            axis4NameLabel.Name = "axis4NameLabel";
            axis4NameLabel.Size = new Size(68, 126);
            axis4NameLabel.TabIndex = 12;
            axis4NameLabel.Text = "轴 4";
            axis4NameLabel.TextAlign = ContentAlignment.MiddleCenter;
            // 
            // axis4FeedbackLayout
            // 
            axis4FeedbackLayout.ColumnCount = 5;
            axis4FeedbackLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            axis4FeedbackLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            axis4FeedbackLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            axis4FeedbackLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            axis4FeedbackLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            axis4FeedbackLayout.Controls.Add(axis4NegativeLimitLamp, 0, 1);
            axis4FeedbackLayout.Controls.Add(axis4OriginLamp, 1, 1);
            axis4FeedbackLayout.Controls.Add(axis4PositiveLimitLamp, 2, 1);
            axis4FeedbackLayout.Controls.Add(axis4PositionIndicator, 0, 0);
            axis4FeedbackLayout.Controls.Add(axis4HomedLamp, 3, 1);
            axis4FeedbackLayout.Controls.Add(axis4EnabledLamp, 4, 1);
            axis4FeedbackLayout.Dock = DockStyle.Fill;
            axis4FeedbackLayout.Location = new Point(72, 404);
            axis4FeedbackLayout.Margin = new Padding(0);
            axis4FeedbackLayout.Name = "axis4FeedbackLayout";
            axis4FeedbackLayout.RowCount = 2;
            axis4FeedbackLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            axis4FeedbackLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            axis4FeedbackLayout.Size = new Size(491, 126);
            axis4FeedbackLayout.TabIndex = 13;
            // 
            // axis4NegativeLimitLamp
            // 
            axis4NegativeLimitLamp.BackColor = Color.FromArgb(241, 245, 249);
            axis4NegativeLimitLamp.Dock = DockStyle.Fill;
            axis4NegativeLimitLamp.Font = new Font("Microsoft YaHei UI", 8F);
            axis4NegativeLimitLamp.ForeColor = Color.FromArgb(100, 116, 139);
            axis4NegativeLimitLamp.Location = new Point(2, 98);
            axis4NegativeLimitLamp.Margin = new Padding(2);
            axis4NegativeLimitLamp.Name = "axis4NegativeLimitLamp";
            axis4NegativeLimitLamp.Size = new Size(94, 26);
            axis4NegativeLimitLamp.TabIndex = 14;
            axis4NegativeLimitLamp.Text = "● 负限位 --";
            axis4NegativeLimitLamp.TextAlign = ContentAlignment.MiddleCenter;
            // 
            // axis4OriginLamp
            // 
            axis4OriginLamp.BackColor = Color.FromArgb(241, 245, 249);
            axis4OriginLamp.Dock = DockStyle.Fill;
            axis4OriginLamp.Font = new Font("Microsoft YaHei UI", 8F);
            axis4OriginLamp.ForeColor = Color.FromArgb(100, 116, 139);
            axis4OriginLamp.Location = new Point(100, 98);
            axis4OriginLamp.Margin = new Padding(2);
            axis4OriginLamp.Name = "axis4OriginLamp";
            axis4OriginLamp.Size = new Size(94, 26);
            axis4OriginLamp.TabIndex = 15;
            axis4OriginLamp.Text = "● 原点 --";
            axis4OriginLamp.TextAlign = ContentAlignment.MiddleCenter;
            // 
            // axis4HomedLamp
            //
            axis4HomedLamp.BackColor = Color.FromArgb(241, 245, 249);
            axis4HomedLamp.Dock = DockStyle.Fill;
            axis4HomedLamp.Font = new Font("Microsoft YaHei UI", 8F);
            axis4HomedLamp.ForeColor = Color.FromArgb(100, 116, 139);
            axis4HomedLamp.Location = new Point(296, 98);
            axis4HomedLamp.Margin = new Padding(2);
            axis4HomedLamp.Name = "axis4HomedLamp";
            axis4HomedLamp.Size = new Size(94, 26);
            axis4HomedLamp.TabIndex = 17;
            axis4HomedLamp.Text = "○ 已回原 --";
            axis4HomedLamp.TextAlign = ContentAlignment.MiddleCenter;
            //
            // axis4EnabledLamp
            //
            axis4EnabledLamp.BackColor = Color.FromArgb(241, 245, 249);
            axis4EnabledLamp.Dock = DockStyle.Fill;
            axis4EnabledLamp.Font = new Font("Microsoft YaHei UI", 8F);
            axis4EnabledLamp.ForeColor = Color.FromArgb(100, 116, 139);
            axis4EnabledLamp.Location = new Point(394, 98);
            axis4EnabledLamp.Margin = new Padding(2);
            axis4EnabledLamp.Name = "axis4EnabledLamp";
            axis4EnabledLamp.Size = new Size(94, 26);
            axis4EnabledLamp.TabIndex = 18;
            axis4EnabledLamp.Text = "○ 已使能 --";
            axis4EnabledLamp.TextAlign = ContentAlignment.MiddleCenter;
            //
            // axis4PositiveLimitLamp
            // 
            axis4PositiveLimitLamp.BackColor = Color.FromArgb(241, 245, 249);
            axis4PositiveLimitLamp.Dock = DockStyle.Fill;
            axis4PositiveLimitLamp.Font = new Font("Microsoft YaHei UI", 8F);
            axis4PositiveLimitLamp.ForeColor = Color.FromArgb(100, 116, 139);
            axis4PositiveLimitLamp.Location = new Point(198, 98);
            axis4PositiveLimitLamp.Margin = new Padding(2);
            axis4PositiveLimitLamp.Name = "axis4PositiveLimitLamp";
            axis4PositiveLimitLamp.Size = new Size(94, 26);
            axis4PositiveLimitLamp.TabIndex = 16;
            axis4PositiveLimitLamp.Text = "● 正限位 --";
            axis4PositiveLimitLamp.TextAlign = ContentAlignment.MiddleCenter;
            // 
            // axis4StatusLabel
            // 
            axis4StatusLabel.Dock = DockStyle.Fill;
            axis4StatusLabel.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            axis4StatusLabel.ForeColor = Color.FromArgb(100, 116, 139);
            axis4StatusLabel.Location = new Point(565, 404);
            axis4StatusLabel.Margin = new Padding(2, 0, 2, 0);
            axis4StatusLabel.Name = "axis4StatusLabel";
            axis4StatusLabel.Size = new Size(94, 126);
            axis4StatusLabel.TabIndex = 14;
            axis4StatusLabel.Text = "未连接";
            axis4StatusLabel.TextAlign = ContentAlignment.MiddleCenter;
            // 
            // overviewGroupCaption
            // 
            overviewGroupCaption.AutoSizeMode = AntdUI.TAutoSize.Auto;
            overviewGroupCaption.ForeColor = Color.FromArgb(15, 23, 42);
            overviewGroupCaption.Location = new Point(12, 2);
            overviewGroupCaption.Margin = new Padding(4);
            overviewGroupCaption.Name = "overviewGroupCaption";
            overviewGroupCaption.Size = new Size(100, 22);
            overviewGroupCaption.TabIndex = 1;
            overviewGroupCaption.Text = "四轴位置总览";
            // 
            // controlGroup
            // 
            controlGroup.BackColor = Color.White;
            controlGroup.BorderColor = Color.FromArgb(203, 213, 225);
            controlGroup.BorderWidth = 1F;
            controlGroup.Controls.Add(controlLayout);
            controlGroup.Controls.Add(controlGroupCaption);
            controlGroup.Dock = DockStyle.Fill;
            controlGroup.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            controlGroup.ForeColor = Color.FromArgb(15, 23, 42);
            controlGroup.Location = new Point(691, 2);
            controlGroup.Margin = new Padding(2);
            controlGroup.Name = "controlGroup";
            controlGroup.Padding = new Padding(12, 40, 12, 12);
            controlGroup.Size = new Size(495, 584);
            controlGroup.TabIndex = 1;
            // 
            // controlLayout
            // 
            controlLayout.ColumnCount = 2;
            controlLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38F));
            controlLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62F));
            controlLayout.Controls.Add(selectedAxisCaptionLabel, 0, 0);
            controlLayout.Controls.Add(axisSelector, 1, 0);
            controlLayout.Controls.Add(selectedStatusCaptionLabel, 0, 1);
            controlLayout.Controls.Add(selectedStatusLabel, 1, 1);
            controlLayout.Controls.Add(selectedActualCaptionLabel, 0, 2);
            controlLayout.Controls.Add(selectedActualLabel, 1, 2);
            controlLayout.Controls.Add(selectedSpeedCaptionLabel, 0, 3);
            controlLayout.Controls.Add(selectedSpeedLabel, 1, 3);
            controlLayout.Controls.Add(jogSpeedCaptionLabel, 0, 4);
            controlLayout.Controls.Add(jogSpeedInput, 1, 4);
            controlLayout.Controls.Add(jogSectionLabel, 0, 5);
            controlLayout.Controls.Add(jogButtonsPanel, 0, 6);
            controlLayout.Controls.Add(singleAxisSectionLabel, 0, 7);
            controlLayout.Controls.Add(singleAxisButtonsPanel, 0, 8);
            controlLayout.Controls.Add(homeOffsetCaptionLabel, 0, 9);
            controlLayout.Controls.Add(homeOffsetEditor, 1, 9);
            controlLayout.Controls.Add(lastJogLabel, 0, 10);
            controlLayout.Controls.Add(helperLabel, 0, 11);
            controlLayout.Dock = DockStyle.Fill;
            controlLayout.Location = new Point(14, 42);
            controlLayout.Margin = new Padding(2);
            controlLayout.Name = "controlLayout";
            controlLayout.RowCount = 12;
            controlLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            controlLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F));
            controlLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F));
            controlLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F));
            controlLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 45F));
            controlLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F));
            controlLayout.RowStyles.Add(new RowStyle());
            controlLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F));
            controlLayout.RowStyles.Add(new RowStyle());
            controlLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            controlLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F));
            controlLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            controlLayout.Size = new Size(467, 528);
            controlLayout.TabIndex = 0;
            // homeOffsetCaptionLabel
            homeOffsetCaptionLabel.Dock = DockStyle.Fill;
            homeOffsetCaptionLabel.Font = new Font("Microsoft YaHei UI", 9F);
            homeOffsetCaptionLabel.ForeColor = Color.FromArgb(71, 85, 105);
            homeOffsetCaptionLabel.Name = "homeOffsetCaptionLabel";
            homeOffsetCaptionLabel.Text = "原点偏移（NC 轴单位）";
            // homeOffsetEditor
            homeOffsetEditor.ColumnCount = 2;
            homeOffsetEditor.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            homeOffsetEditor.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108F));
            homeOffsetEditor.Controls.Add(homeOffsetTextBox, 0, 0);
            homeOffsetEditor.Controls.Add(saveHomeOffsetButton, 1, 0);
            homeOffsetEditor.Dock = DockStyle.Fill;
            homeOffsetEditor.Margin = new Padding(0);
            homeOffsetEditor.Name = "homeOffsetEditor";
            homeOffsetEditor.RowCount = 1;
            homeOffsetEditor.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            // homeOffsetTextBox
            homeOffsetTextBox.AccessibleName = "原点偏移（NC 轴单位）";
            homeOffsetTextBox.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            homeOffsetTextBox.Name = "homeOffsetTextBox";
            homeOffsetTextBox.Text = "0";
            // saveHomeOffsetButton
            saveHomeOffsetButton.Dock = DockStyle.Fill;
            saveHomeOffsetButton.BorderWidth = 1F;
            saveHomeOffsetButton.DefaultBack = Color.FromArgb(248, 250, 252);
            saveHomeOffsetButton.DefaultBorderColor = Color.FromArgb(203, 213, 225);
            saveHomeOffsetButton.Name = "saveHomeOffsetButton";
            saveHomeOffsetButton.Text = "保存偏移";
            saveHomeOffsetButton.Click += SaveHomeOffsetButton_Click;
            // 
            // selectedAxisCaptionLabel
            // 
            selectedAxisCaptionLabel.Dock = DockStyle.Fill;
            selectedAxisCaptionLabel.Font = new Font("Microsoft YaHei UI", 9F);
            selectedAxisCaptionLabel.ForeColor = Color.FromArgb(71, 85, 105);
            selectedAxisCaptionLabel.Location = new Point(2, 0);
            selectedAxisCaptionLabel.Margin = new Padding(2, 0, 2, 0);
            selectedAxisCaptionLabel.Name = "selectedAxisCaptionLabel";
            selectedAxisCaptionLabel.Size = new Size(192, 40);
            selectedAxisCaptionLabel.TabIndex = 0;
            selectedAxisCaptionLabel.Text = "控制轴";
            // 
            // axisSelector
            // 
            axisSelector.Dock = DockStyle.Fill;
            axisSelector.Font = new Font("Microsoft YaHei UI", 10F);
            axisSelector.ForeColor = Color.FromArgb(15, 23, 42);
            axisSelector.Items.AddRange(new object[] { "轴 1", "轴 2", "轴 3", "轴 4" });
            axisSelector.List = true;
            axisSelector.Location = new Point(198, 2);
            axisSelector.Margin = new Padding(2);
            axisSelector.Name = "axisSelector";
            axisSelector.Size = new Size(267, 36);
            axisSelector.TabIndex = 0;
            axisSelector.WaveSize = 0;
            axisSelector.SelectedIndexChanged += AxisSelector_SelectedIndexChanged;
            // 
            // selectedStatusCaptionLabel
            // 
            selectedStatusCaptionLabel.Dock = DockStyle.Fill;
            selectedStatusCaptionLabel.Font = new Font("Microsoft YaHei UI", 9F);
            selectedStatusCaptionLabel.ForeColor = Color.FromArgb(71, 85, 105);
            selectedStatusCaptionLabel.Location = new Point(2, 40);
            selectedStatusCaptionLabel.Margin = new Padding(2, 0, 2, 0);
            selectedStatusCaptionLabel.Name = "selectedStatusCaptionLabel";
            selectedStatusCaptionLabel.Size = new Size(192, 32);
            selectedStatusCaptionLabel.TabIndex = 1;
            selectedStatusCaptionLabel.Text = "当前状态";
            // 
            // selectedStatusLabel
            // 
            selectedStatusLabel.Dock = DockStyle.Fill;
            selectedStatusLabel.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            selectedStatusLabel.ForeColor = Color.FromArgb(100, 116, 139);
            selectedStatusLabel.Location = new Point(198, 40);
            selectedStatusLabel.Margin = new Padding(2, 0, 2, 0);
            selectedStatusLabel.Name = "selectedStatusLabel";
            selectedStatusLabel.Size = new Size(267, 32);
            selectedStatusLabel.TabIndex = 2;
            selectedStatusLabel.Text = "未连接";
            // 
            // selectedActualCaptionLabel
            // 
            selectedActualCaptionLabel.Dock = DockStyle.Fill;
            selectedActualCaptionLabel.Font = new Font("Microsoft YaHei UI", 9F);
            selectedActualCaptionLabel.ForeColor = Color.FromArgb(71, 85, 105);
            selectedActualCaptionLabel.Location = new Point(2, 72);
            selectedActualCaptionLabel.Margin = new Padding(2, 0, 2, 0);
            selectedActualCaptionLabel.Name = "selectedActualCaptionLabel";
            selectedActualCaptionLabel.Size = new Size(192, 32);
            selectedActualCaptionLabel.TabIndex = 3;
            selectedActualCaptionLabel.Text = "实际位置";
            // 
            // selectedActualLabel
            // 
            selectedActualLabel.Dock = DockStyle.Fill;
            selectedActualLabel.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            selectedActualLabel.ForeColor = Color.FromArgb(29, 78, 216);
            selectedActualLabel.Location = new Point(198, 72);
            selectedActualLabel.Margin = new Padding(2, 0, 2, 0);
            selectedActualLabel.Name = "selectedActualLabel";
            selectedActualLabel.Size = new Size(267, 32);
            selectedActualLabel.TabIndex = 4;
            selectedActualLabel.Text = "--";
            // 
            // selectedSpeedCaptionLabel
            // 
            selectedSpeedCaptionLabel.Dock = DockStyle.Fill;
            selectedSpeedCaptionLabel.Font = new Font("Microsoft YaHei UI", 9F);
            selectedSpeedCaptionLabel.ForeColor = Color.FromArgb(71, 85, 105);
            selectedSpeedCaptionLabel.Location = new Point(2, 104);
            selectedSpeedCaptionLabel.Margin = new Padding(2, 0, 2, 0);
            selectedSpeedCaptionLabel.Name = "selectedSpeedCaptionLabel";
            selectedSpeedCaptionLabel.Size = new Size(192, 32);
            selectedSpeedCaptionLabel.TabIndex = 7;
            selectedSpeedCaptionLabel.Text = "实际速度（带方向）";
            // 
            // selectedSpeedLabel
            // 
            selectedSpeedLabel.Dock = DockStyle.Fill;
            selectedSpeedLabel.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            selectedSpeedLabel.ForeColor = Color.FromArgb(71, 85, 105);
            selectedSpeedLabel.Location = new Point(198, 104);
            selectedSpeedLabel.Margin = new Padding(2, 0, 2, 0);
            selectedSpeedLabel.Name = "selectedSpeedLabel";
            selectedSpeedLabel.Size = new Size(267, 32);
            selectedSpeedLabel.TabIndex = 8;
            selectedSpeedLabel.Text = "--";
            // 
            // jogSpeedCaptionLabel
            // 
            jogSpeedCaptionLabel.Dock = DockStyle.Fill;
            jogSpeedCaptionLabel.Font = new Font("Microsoft YaHei UI", 9F);
            jogSpeedCaptionLabel.ForeColor = Color.FromArgb(71, 85, 105);
            jogSpeedCaptionLabel.Location = new Point(2, 136);
            jogSpeedCaptionLabel.Margin = new Padding(2, 0, 2, 0);
            jogSpeedCaptionLabel.Name = "jogSpeedCaptionLabel";
            jogSpeedCaptionLabel.Size = new Size(192, 45);
            jogSpeedCaptionLabel.TabIndex = 9;
            jogSpeedCaptionLabel.Text = "点动速度";
            // 
            // jogSpeedInput
            // 
            jogSpeedInput.DecimalPlaces = 1;
            jogSpeedInput.Dock = DockStyle.Fill;
            jogSpeedInput.Font = new Font("Microsoft YaHei UI", 10F);
            jogSpeedInput.ForeColor = Color.FromArgb(15, 23, 42);
            jogSpeedInput.Increment = new decimal(new int[] { 5, 0, 0, 65536 });
            jogSpeedInput.Location = new Point(198, 138);
            jogSpeedInput.Margin = new Padding(2);
            jogSpeedInput.Maximum = new decimal(new int[] { 180, 0, 0, 0 });
            jogSpeedInput.Minimum = new decimal(new int[] { 1, 0, 0, 0 });
            jogSpeedInput.Name = "jogSpeedInput";
            jogSpeedInput.Size = new Size(267, 41);
            jogSpeedInput.TabIndex = 1;
            jogSpeedInput.Text = "10.0";
            jogSpeedInput.Value = new decimal(new int[] { 10, 0, 0, 0 });
            jogSpeedInput.WaveSize = 0;
            // 
            // jogSectionLabel
            // 
            controlLayout.SetColumnSpan(jogSectionLabel, 2);
            jogSectionLabel.Dock = DockStyle.Fill;
            jogSectionLabel.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            jogSectionLabel.ForeColor = Color.FromArgb(29, 78, 216);
            jogSectionLabel.Location = new Point(2, 181);
            jogSectionLabel.Margin = new Padding(2, 0, 2, 0);
            jogSectionLabel.Name = "jogSectionLabel";
            jogSectionLabel.Padding = new Padding(0, 8, 0, 0);
            jogSectionLabel.Size = new Size(463, 32);
            jogSectionLabel.TabIndex = 10;
            jogSectionLabel.Text = "点动控制";
            // 
            // jogButtonsPanel
            // 
            jogButtonsPanel.AutoSize = true;
            jogButtonsPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            controlLayout.SetColumnSpan(jogButtonsPanel, 2);
            jogButtonsPanel.Controls.Add(jogNegativeButton);
            jogButtonsPanel.Controls.Add(jogPositiveButton);
            jogButtonsPanel.Dock = DockStyle.Top;
            jogButtonsPanel.Location = new Point(0, 213);
            jogButtonsPanel.Margin = new Padding(0);
            jogButtonsPanel.Name = "jogButtonsPanel";
            jogButtonsPanel.Size = new Size(467, 58);
            jogButtonsPanel.TabIndex = 11;
            // 
            // jogNegativeButton
            // 
            jogNegativeButton.BackColor = Color.FromArgb(248, 250, 252);
            jogNegativeButton.BackHover = Color.FromArgb(226, 232, 240);
            jogNegativeButton.BorderWidth = 1F;
            jogNegativeButton.Cursor = Cursors.Hand;
            jogNegativeButton.DefaultBack = Color.FromArgb(248, 250, 252);
            jogNegativeButton.DefaultBorderColor = Color.FromArgb(203, 213, 225);
            jogNegativeButton.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            jogNegativeButton.ForeColor = Color.FromArgb(15, 23, 42);
            jogNegativeButton.Location = new Point(2, 2);
            jogNegativeButton.Margin = new Padding(2);
            jogNegativeButton.Name = "jogNegativeButton";
            jogNegativeButton.Size = new Size(160, 54);
            jogNegativeButton.TabIndex = 11;
            jogNegativeButton.Text = "← 负向点动";
            jogNegativeButton.MouseDown += JogNegativeButton_MouseDown;
            jogNegativeButton.MouseLeave += JogButton_MouseUp;
            jogNegativeButton.MouseUp += JogButton_MouseUp;
            // 
            // jogPositiveButton
            // 
            jogPositiveButton.BackColor = Color.FromArgb(248, 250, 252);
            jogPositiveButton.BackHover = Color.FromArgb(226, 232, 240);
            jogPositiveButton.BorderWidth = 1F;
            jogPositiveButton.Cursor = Cursors.Hand;
            jogPositiveButton.DefaultBack = Color.FromArgb(248, 250, 252);
            jogPositiveButton.DefaultBorderColor = Color.FromArgb(203, 213, 225);
            jogPositiveButton.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            jogPositiveButton.ForeColor = Color.FromArgb(15, 23, 42);
            jogPositiveButton.Location = new Point(166, 2);
            jogPositiveButton.Margin = new Padding(2);
            jogPositiveButton.Name = "jogPositiveButton";
            jogPositiveButton.Size = new Size(160, 54);
            jogPositiveButton.TabIndex = 12;
            jogPositiveButton.Text = "正向点动 →";
            jogPositiveButton.MouseDown += JogPositiveButton_MouseDown;
            jogPositiveButton.MouseLeave += JogButton_MouseUp;
            jogPositiveButton.MouseUp += JogButton_MouseUp;
            // 
            // singleAxisSectionLabel
            // 
            controlLayout.SetColumnSpan(singleAxisSectionLabel, 2);
            singleAxisSectionLabel.Dock = DockStyle.Fill;
            singleAxisSectionLabel.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            singleAxisSectionLabel.ForeColor = Color.FromArgb(29, 78, 216);
            singleAxisSectionLabel.Location = new Point(2, 271);
            singleAxisSectionLabel.Margin = new Padding(2, 0, 2, 0);
            singleAxisSectionLabel.Name = "singleAxisSectionLabel";
            singleAxisSectionLabel.Padding = new Padding(0, 8, 0, 0);
            singleAxisSectionLabel.Size = new Size(463, 32);
            singleAxisSectionLabel.TabIndex = 13;
            singleAxisSectionLabel.Text = "单轴动作（仅操作选定轴）";
            // 
            // singleAxisButtonsPanel
            // 
            singleAxisButtonsPanel.AutoSize = true;
            singleAxisButtonsPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            controlLayout.SetColumnSpan(singleAxisButtonsPanel, 2);
            singleAxisButtonsPanel.Controls.Add(enableSelectedButton);
            singleAxisButtonsPanel.Controls.Add(disableSelectedButton);
            singleAxisButtonsPanel.Controls.Add(resetSelectedButton);
            singleAxisButtonsPanel.Controls.Add(homeSelectedButton);
            singleAxisButtonsPanel.Controls.Add(stopSelectedButton);
            singleAxisButtonsPanel.SetFlowBreak(resetSelectedButton, true);
            singleAxisButtonsPanel.Dock = DockStyle.Top;
            singleAxisButtonsPanel.Location = new Point(0, 303);
            singleAxisButtonsPanel.Margin = new Padding(0);
            singleAxisButtonsPanel.Name = "singleAxisButtonsPanel";
            singleAxisButtonsPanel.Size = new Size(467, 112);
            singleAxisButtonsPanel.TabIndex = 14;
            //
            // enableSelectedButton
            //
            enableSelectedButton.BackColor = Color.FromArgb(248, 250, 252);
            enableSelectedButton.BackHover = Color.FromArgb(226, 232, 240);
            enableSelectedButton.BorderWidth = 1F;
            enableSelectedButton.Cursor = Cursors.Hand;
            enableSelectedButton.DefaultBack = Color.FromArgb(248, 250, 252);
            enableSelectedButton.DefaultBorderColor = Color.FromArgb(203, 213, 225);
            enableSelectedButton.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            enableSelectedButton.ForeColor = Color.FromArgb(15, 23, 42);
            enableSelectedButton.Location = new Point(2, 2);
            enableSelectedButton.Margin = new Padding(2);
            enableSelectedButton.Name = "enableSelectedButton";
            enableSelectedButton.Size = new Size(124, 50);
            enableSelectedButton.TabIndex = 0;
            enableSelectedButton.Text = "使能";
            enableSelectedButton.Click += EnableSelectedButton_Click;
            //
            // disableSelectedButton
            //
            disableSelectedButton.BackColor = Color.FromArgb(248, 250, 252);
            disableSelectedButton.BackHover = Color.FromArgb(226, 232, 240);
            disableSelectedButton.BorderWidth = 1F;
            disableSelectedButton.Cursor = Cursors.Hand;
            disableSelectedButton.DefaultBack = Color.FromArgb(248, 250, 252);
            disableSelectedButton.DefaultBorderColor = Color.FromArgb(203, 213, 225);
            disableSelectedButton.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            disableSelectedButton.ForeColor = Color.FromArgb(15, 23, 42);
            disableSelectedButton.Location = new Point(130, 2);
            disableSelectedButton.Margin = new Padding(2);
            disableSelectedButton.Name = "disableSelectedButton";
            disableSelectedButton.Size = new Size(124, 50);
            disableSelectedButton.TabIndex = 1;
            disableSelectedButton.Text = "撤使能";
            disableSelectedButton.Click += DisableSelectedButton_Click;
            //
            // resetSelectedButton
            //
            resetSelectedButton.BackColor = Color.FromArgb(248, 250, 252);
            resetSelectedButton.BackHover = Color.FromArgb(226, 232, 240);
            resetSelectedButton.BorderWidth = 1F;
            resetSelectedButton.Cursor = Cursors.Hand;
            resetSelectedButton.DefaultBack = Color.FromArgb(248, 250, 252);
            resetSelectedButton.DefaultBorderColor = Color.FromArgb(203, 213, 225);
            resetSelectedButton.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            resetSelectedButton.ForeColor = Color.FromArgb(15, 23, 42);
            resetSelectedButton.Location = new Point(258, 2);
            resetSelectedButton.Margin = new Padding(2);
            resetSelectedButton.Name = "resetSelectedButton";
            resetSelectedButton.Size = new Size(124, 50);
            resetSelectedButton.TabIndex = 2;
            resetSelectedButton.Text = "报警复位";
            resetSelectedButton.Click += ResetSelectedButton_Click;
            //
            // homeSelectedButton
            // 
            homeSelectedButton.BackColor = Color.FromArgb(248, 250, 252);
            homeSelectedButton.BackHover = Color.FromArgb(226, 232, 240);
            homeSelectedButton.BorderWidth = 1F;
            homeSelectedButton.Cursor = Cursors.Hand;
            homeSelectedButton.DefaultBack = Color.FromArgb(248, 250, 252);
            homeSelectedButton.DefaultBorderColor = Color.FromArgb(203, 213, 225);
            homeSelectedButton.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            homeSelectedButton.ForeColor = Color.FromArgb(15, 23, 42);
            homeSelectedButton.Location = new Point(2, 56);
            homeSelectedButton.Margin = new Padding(2);
            homeSelectedButton.Name = "homeSelectedButton";
            homeSelectedButton.Size = new Size(160, 54);
            homeSelectedButton.TabIndex = 14;
            homeSelectedButton.Text = "选定轴回零";
            homeSelectedButton.Click += HomeSelectedButton_Click;
            // 
            // stopSelectedButton
            // 
            stopSelectedButton.BackColor = Color.FromArgb(185, 28, 28);
            stopSelectedButton.Cursor = Cursors.Hand;
            stopSelectedButton.DefaultBack = Color.FromArgb(185, 28, 28);
            stopSelectedButton.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            stopSelectedButton.ForeColor = Color.White;
            stopSelectedButton.Location = new Point(166, 56);
            stopSelectedButton.Margin = new Padding(2);
            stopSelectedButton.Name = "stopSelectedButton";
            stopSelectedButton.Size = new Size(160, 54);
            stopSelectedButton.TabIndex = 15;
            stopSelectedButton.Text = "选定轴停止";
            stopSelectedButton.Click += StopSelectedButton_Click;
            // 
            // lastJogLabel
            //
            controlLayout.SetColumnSpan(lastJogLabel, 2);
            lastJogLabel.Dock = DockStyle.Fill;
            lastJogLabel.Font = new Font("Microsoft YaHei UI", 9F);
            lastJogLabel.ForeColor = Color.FromArgb(29, 78, 216);
            lastJogLabel.Name = "lastJogLabel";
            lastJogLabel.Margin = new Padding(2, 0, 2, 0);
            lastJogLabel.Text = "最近点动：暂无记录";
            lastJogLabel.TabIndex = 18;
            //
            // helperLabel
            // 
            controlLayout.SetColumnSpan(helperLabel, 2);
            helperLabel.Dock = DockStyle.Fill;
            helperLabel.Font = new Font("Microsoft YaHei UI", 9F);
            helperLabel.ForeColor = Color.FromArgb(100, 116, 139);
            helperLabel.Location = new Point(2, 361);
            helperLabel.Margin = new Padding(2, 0, 2, 0);
            helperLabel.Name = "helperLabel";
            helperLabel.Padding = new Padding(0, 4, 0, 0);
            helperLabel.Size = new Size(463, 167);
            helperLabel.TabIndex = 10;
            helperLabel.TextAlign = ContentAlignment.TopLeft;
            helperLabel.Text = "提示：点动按钮按下运行，松开立即停止。";
            // 
            // controlGroupCaption
            // 
            controlGroupCaption.AutoSizeMode = AntdUI.TAutoSize.Auto;
            controlGroupCaption.ForeColor = Color.FromArgb(15, 23, 42);
            controlGroupCaption.Location = new Point(12, 2);
            controlGroupCaption.Margin = new Padding(4);
            controlGroupCaption.Name = "controlGroupCaption";
            controlGroupCaption.Size = new Size(117, 22);
            controlGroupCaption.TabIndex = 1;
            controlGroupCaption.Text = "选定轴手动操作";
            // 
            // Manual
            // 
            AutoScaleDimensions = new SizeF(120F, 120F);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScroll = true;
            AutoScrollMinSize = new Size(1080, 780);
            BackColor = Color.FromArgb(241, 245, 249);
            Controls.Add(pagePanel);
            Font = new Font("Microsoft YaHei UI", 9F);
            ForeColor = Color.FromArgb(15, 23, 42);
            Margin = new Padding(2);
            Name = "Manual";
            Size = new Size(1232, 695);
            pagePanel.ResumeLayout(false);
            rootLayout.ResumeLayout(false);
            rootLayout.PerformLayout();
            headerPanel.ResumeLayout(false);
            globalActionsPanel.ResumeLayout(false);
            contentLayout.ResumeLayout(false);
            overviewGroup.ResumeLayout(false);
            overviewGroup.PerformLayout();
            axisOverviewLayout.ResumeLayout(false);
            axis1FeedbackLayout.ResumeLayout(false);
            axis2FeedbackLayout.ResumeLayout(false);
            axis3FeedbackLayout.ResumeLayout(false);
            axis4FeedbackLayout.ResumeLayout(false);
            controlGroup.ResumeLayout(false);
            controlGroup.PerformLayout();
            controlLayout.ResumeLayout(false);
            controlLayout.PerformLayout();
            jogButtonsPanel.ResumeLayout(false);
            singleAxisButtonsPanel.ResumeLayout(false);
            ResumeLayout(false);
        }

    }
}
