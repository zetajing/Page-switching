namespace Page_switching;

// 只供实测波谱分析绘制理论对照曲线，不生成运动点位。
internal static class TheoreticalSpectrum
{
    internal static Func<double, double> Create(int spectrum, double height, double period, double gamma)
    {
        switch (spectrum)
        {
            case 1:
                return CreateJonswapSpectrum(height, period, gamma);
            case 4:
            case 6:
                return CreateBretschneiderSpectrum(height, period);
            case 9:
                return CreateIttcSpectrum(height, period);
            default:
                throw new InvalidOperationException("内置分析支持 JONSWAP、B 谱、P-M 和 ITTC。");
        }
    }

    // 创建 Bretschneider/B 谱函数。
    private static Func<double, double> CreateBretschneiderSpectrum(double height, double period)
    {
        var peakFrequency = 1.0 / period;
        const double beta = 1.25;
        var coefficient = beta * height * height * Math.Pow(peakFrequency, 4) / 4.0;
        return frequency => coefficient * FMinusFiveShape(frequency, peakFrequency, beta);
    }

    // 创建 ITTC 两参数谱函数。
    private static Func<double, double> CreateIttcSpectrum(double height, double period)
    {
        var b = 1.0 / (Math.PI * Math.Pow(period, 4));
        var coefficient = b * height * height / 4.0;
        return frequency =>
        {
            if (frequency <= 0)
            {
                return 0;
            }

            var inverseFourth = 1.0 / Math.Pow(frequency, 4);
            return b * inverseFourth > 745.0
                ? 0
                : coefficient * Math.Exp((-5.0 * Math.Log(frequency)) - (b * inverseFourth));
        };
    }

    // 创建按有效波高归一化的 JONSWAP 谱函数。
    private static Func<double, double> CreateJonswapSpectrum(double height, double period, double gamma)
    {
        if (gamma <= 0)
        {
            throw new InvalidOperationException("JONSWAP 谱峰因子必须大于 0。");
        }

        var peakFrequency = 1.0 / period;
        double Shape(double frequency)
        {
            if (frequency <= 0)
            {
                return 0;
            }

            var baseShape = FMinusFiveShape(frequency, peakFrequency, 1.25);
            var sigma = frequency <= peakFrequency ? 0.07 : 0.09;
            var distance = (frequency - peakFrequency) / (sigma * peakFrequency);
            return baseShape * Math.Pow(gamma, Math.Exp(-0.5 * distance * distance));
        }

        var energy = Integrate(Shape, peakFrequency * 0.01, peakFrequency * 10.0);
        if (!double.IsFinite(energy) || energy <= 0)
        {
            throw new InvalidOperationException("JONSWAP 频谱无法计算有效能量。");
        }

        var scale = height * height / 16.0 / energy;
        return frequency => scale * Shape(frequency);
    }

    // 返回 f^-5 指数谱的基础形状。
    private static double FMinusFiveShape(double frequency, double characteristicFrequency, double beta)
    {
        if (frequency <= 0)
        {
            return 0;
        }

        var ratio = characteristicFrequency / frequency;
        var ratioToFourth = Math.Pow(ratio, 4);
        return !double.IsFinite(ratioToFourth) || beta * ratioToFourth > 745.0
            ? 0
            : Math.Exp((-5.0 * Math.Log(frequency)) - (beta * ratioToFourth));
    }

    // 用辛普森法计算频谱总能量。
    private static double Integrate(Func<double, double> function, double minimum, double maximum)
    {
        const int intervals = 2000;
        var step = (maximum - minimum) / intervals;
        var total = function(minimum) + function(maximum);
        for (var index = 1; index < intervals; index++)
        {
            total += (index % 2 == 0 ? 2.0 : 4.0) * function(minimum + index * step);
        }

        return total * step / 3.0;
    }
}
