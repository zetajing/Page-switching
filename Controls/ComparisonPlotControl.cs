using System.ComponentModel;

namespace Page_switching;

// 对比曲线沿用原始 X/Y 数据和单位，只统一显示控件，不进行物理换算。
// 对比曲线沿用原始 X/Y 数据和单位，只统一显示控件，不进行物理换算。
public sealed partial class ComparisonPlotControl : UserControl
{
    private string _horizontalCaption = "Frequency (Hz)";
    private string _verticalCaption = "S(f) (m²·s)";
    private string _firstCaption = "理论谱";
    private string _secondCaption = "实测谱";
    private ScottPlot.Plottables.Scatter? _firstCurve;
    private ScottPlot.Plottables.Scatter? _secondCurve;

    public ComparisonPlotControl()
    {
        InitializeComponent();
        plotView.Plot.Font.Set("Microsoft YaHei UI");
        ApplyCaptions();
        plotView.Plot.Axes.SetLimits(0, 1, -1, 1);
    }

    [DefaultValue("Frequency (Hz)")]
    public string HorizontalCaption
    {
        get => _horizontalCaption;
        set
        {
            _horizontalCaption = value ?? string.Empty;
            ApplyCaptions();
        }
    }

    [DefaultValue("S(f) (m²·s)")]
    public string VerticalCaption
    {
        get => _verticalCaption;
        set
        {
            _verticalCaption = value ?? string.Empty;
            ApplyCaptions();
        }
    }

    [DefaultValue("理论谱")]
    public string FirstCaption
    {
        get => _firstCaption;
        set
        {
            _firstCaption = value ?? string.Empty;
            ApplyCaptions();
        }
    }

    [DefaultValue("实测谱")]
    public string SecondCaption
    {
        get => _secondCaption;
        set
        {
            _secondCaption = value ?? string.Empty;
            ApplyCaptions();
        }
    }

    private void ApplyCaptions()
    {
        if (plotView is null || IsDisposed || Disposing)
        {
            return;
        }

        plotView.Plot.XLabel(_horizontalCaption);
        plotView.Plot.YLabel(_verticalCaption);

        if (_firstCurve is not null)
        {
            _firstCurve.LegendText = _firstCaption;
        }

        if (_secondCurve is not null)
        {
            _secondCurve.LegendText = _secondCaption;
        }

        plotView.Refresh();
    }

    internal void SetSeries(
        double[] x, double[] first, double[] second)
    {
        ValidateSeriesLengths(x, first, second);
        if (IsDisposed || Disposing)
        {
            return;
        }

        ClearPlot();
        if (x.Length == 0)
        {
            return;
        }

        AddFirstCurve(x, first);
        if (second.Length > 0)
        {
            AddSecondCurve(x, second);
        }

        plotView.Plot.ShowLegend();
        FitSeries();
        ApplyCaptions();
    }

    private static void ValidateSeriesLengths(
        double[] x, double[] first, double[] second)
    {
        if (x.Length != first.Length)
        {
            throw new ArgumentException("曲线坐标数量不一致。");
        }

        if (second.Length != 0 && x.Length != second.Length)
        {
            throw new ArgumentException("曲线坐标数量不一致。");
        }
    }

    private void ClearPlot()
    {
        plotView.Plot.Clear();
        _firstCurve = null;
        _secondCurve = null;
        emptyLabel.Visible = true;
        plotView.Plot.HideLegend();
        plotView.Plot.Axes.SetLimits(0, 1, -1, 1);
    }

    private void AddFirstCurve(double[] x, double[] values)
    {
        _firstCurve = plotView.Plot.Add.Scatter(
            x.ToArray(), values.ToArray());
        _firstCurve.Color = ScottPlot.Color.FromColor(UiPalette.Primary);
        _firstCurve.MarkerSize = x.Length == 1 ? 6 : 0;
        emptyLabel.Visible = false;
    }

    private void AddSecondCurve(double[] x, double[] values)
    {
        _secondCurve = plotView.Plot.Add.Scatter(
            x.ToArray(), values.ToArray());
        _secondCurve.Color = ScottPlot.Color.FromColor(UiPalette.Danger);
        _secondCurve.MarkerSize = x.Length == 1 ? 6 : 0;
    }

    // 保留原对比图包含零基准的纵轴范围，缩放不改变原始数据或单位。
    private void FitSeries()
    {
        plotView.Plot.Axes.AutoScale();
        var limits = plotView.Plot.Axes.GetLimits();

        // 纵轴至少包含 0，方便比较谱密度的正值和零基准。
        double bottom = Math.Min(0, limits.Bottom);
        double top = Math.Max(0, limits.Top);
        plotView.Plot.Axes.SetLimitsY(bottom, top);
    }
    private void ResetViewButton_Click(object? sender, EventArgs e)
    {
        bool has_curve = plotView.Plot.GetPlottables().Any();
        if (has_curve)
        {
            FitSeries();
        }

        plotView.Refresh();
        if (LicenseManager.UsageMode != LicenseUsageMode.Designtime && !DesignMode && Site?.DesignMode != true)
            OperationJournal.Record("对比曲线", "已复位曲线视图");
    }
}
