using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace Page_switching;

public sealed class ServoPositionIndicator : Control
{
    // 以下尺寸为控件像素。显示范围只决定刻度，不改变 PLC 运动限位。
    private const float TRACK_MARGIN = 26f;
    private const float MARKER_RADIUS = 7f;
    private const float VALUE_TEXT_TOP = 6f;

    private double _minimumPosition = -20;
    private double _maximumPosition = 20;
    private double? _actualPosition;
    private string _unitText = "原始单位";
    private bool _isConnected;
    private bool _hasAlarm;
    private bool _positiveLimit;
    private bool _negativeLimit;

    // 初始化伺服位置指示器的字体、颜色和双缓冲绘制。
    public ServoPositionIndicator()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);

        BackColor = UiPalette.Surface;
        ForeColor = UiPalette.Text;
        MinimumSize = new Size(180, 66);
        Height = 82;
        TabStop = false;
    }

    [Category("位置")]
    public double MinimumPosition
    {
        get => _minimumPosition;
        set
        {
            if (value >= _maximumPosition)
            {
                return;
            }

            _minimumPosition = value;
            Invalidate();
        }
    }

    [Category("位置")]
    public double MaximumPosition
    {
        get => _maximumPosition;
        set
        {
            if (value <= _minimumPosition)
            {
                return;
            }

            _maximumPosition = value;
            Invalidate();
        }
    }

    [Category("位置")]
    public double? ActualPosition
    {
        get => _actualPosition;
        set
        {
            _actualPosition = value;
            Invalidate();
        }
    }

    [Category("位置")]
    public string UnitText
    {
        get => _unitText;
        set
        {
            _unitText = value ?? string.Empty;
            Invalidate();
        }
    }

    [Category("状态")]
    public bool IsConnected
    {
        get => _isConnected;
        set
        {
            _isConnected = value;
            Invalidate();
        }
    }

    [Category("状态")]
    public bool HasAlarm
    {
        get => _hasAlarm;
        set
        {
            _hasAlarm = value;
            Invalidate();
        }
    }

    [Category("状态")]
    public bool PositiveLimit
    {
        get => _positiveLimit;
        set
        {
            _positiveLimit = value;
            Invalidate();
        }
    }

    [Category("状态")]
    public bool NegativeLimit
    {
        get => _negativeLimit;
        set
        {
            _negativeLimit = value;
            Invalidate();
        }
    }

    // 使用最新轴状态更新位置、范围、单位和连接状态。
    public void Update(AxisSnapshot snapshot, string unit, double minimum, double maximum, bool connected)
    {
        MinimumPosition = minimum;
        MaximumPosition = maximum;
        UnitText = unit;
        ActualPosition = snapshot.ActualPosition;
        HasAlarm = snapshot.HasAlarm;
        PositiveLimit = snapshot.PositiveLimit;
        NegativeLimit = snapshot.NegativeLimit;
        IsConnected = connected;
    }

    // 绘制位置刻度、当前位置和轴状态。
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        Graphics graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.Clear(BackColor);

        float left = TRACK_MARGIN;
        float right = Math.Max(left + 20, Width - TRACK_MARGIN);
        float track_y = Math.Min(Height - 23f, 45f);

        DrawTrack(graphics, left, right, track_y);
        using var muted_brush = new SolidBrush(UiPalette.Muted);
        if (_actualPosition.HasValue && _isConnected)
        {
            DrawActualPosition(graphics, _actualPosition.Value, left, right, track_y);
        }
        else
        {
            float center = (left + right) / 2;
            DrawCenteredString(graphics, "暂无位置数据", Font, muted_brush, center, VALUE_TEXT_TOP);
        }

        string minimum_text = $"{_minimumPosition:0.##}{_unitText}";
        string maximum_text = $"{_maximumPosition:0.##}{_unitText}";
        DrawAlignedString(graphics, minimum_text, Font, muted_brush, left, Height - 20);
        DrawAlignedString(graphics, maximum_text, Font, muted_brush, right, Height - 20, rightAligned: true);
    }

    private void DrawTrack(Graphics graphics, float left, float right, float track_y)
    {
        using var border_pen = new Pen(UiPalette.Border);
        var border = new Rectangle(0, 0, Math.Max(0, Width - 1), Math.Max(0, Height - 1));
        graphics.DrawRectangle(border_pen, border);

        using var track_pen = new Pen(UiPalette.Border, 8)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };
        graphics.DrawLine(track_pen, left, track_y, right, track_y);

        // 刻度范围不一定左右对称，零点也要按位置比例换算。
        float zero_x = MapPosition(0, left, right);
        using var zero_pen = new Pen(UiPalette.Muted, 1) { DashStyle = DashStyle.Dash };
        graphics.DrawLine(zero_pen, zero_x, track_y - 13, zero_x, track_y + 13);
    }

    private void DrawActualPosition(Graphics graphics, double position, float left, float right, float track_y)
    {
        float actual_x = MapPosition(position, left, right);
        float diameter = MARKER_RADIUS * 2;
        using var brush = new SolidBrush(GetActualColor());
        graphics.FillEllipse(brush, actual_x - MARKER_RADIUS, track_y - MARKER_RADIUS, diameter, diameter);

        // 超出刻度时圆点停在端点，文字仍显示实际反馈值。
        string text = $"{position:0.##}{_unitText}";
        DrawCenteredString(graphics, text, Font, brush, actual_x, VALUE_TEXT_TOP);
    }

    // 先计算位置在显示范围内的比例，再映射到轨道的像素坐标。
    private float MapPosition(double position, float left, float right)
    {
        double range = _maximumPosition - _minimumPosition;
        double ratio = (position - _minimumPosition) / range;
        double display_ratio = Math.Clamp(ratio, 0, 1);
        return left + (float)((right - left) * display_ratio);
    }

    // 同时收到报警和限位信号时，优先显示报警颜色。
    private Color GetActualColor()
    {
        if (_hasAlarm)
        {
            return UiPalette.Danger;
        }

        if (_positiveLimit || _negativeLimit)
        {
            return UiPalette.Warning;
        }

        return UiPalette.Primary;
    }

    // 尽量跟随当前位置，靠近两端时把文字留在控件内，长单位也不会被裁掉。
    private void DrawCenteredString(Graphics graphics, string text, Font font, Brush brush, float centerX, float y)
    {
        var size = graphics.MeasureString(text, font);
        float centered_left = centerX - size.Width / 2;
        float rightmost_left = Math.Max(4, Width - size.Width - 4);
        float x = Math.Clamp(centered_left, 4, rightmost_left);
        graphics.DrawString(text, font, brush, x, y);
    }

    // 按左对齐或右对齐方式绘制文字。
    private static void DrawAlignedString(
        Graphics graphics, string text, Font font, Brush brush, float x, float y, bool rightAligned = false)
    {
        var size = graphics.MeasureString(text, font);
        graphics.DrawString(text, font, brush, rightAligned ? x - size.Width : x, y);
    }
}
