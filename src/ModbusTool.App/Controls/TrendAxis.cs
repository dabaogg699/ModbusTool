// © 2026 工控菜鸡刘 · ModbusTool · MIT License
using System.Globalization;

namespace ModbusTool.App.Controls;

/// <summary>趋势图坐标范围计算结果（横轴为本地时间 OADate 天，纵轴为工程量）。</summary>
public readonly record struct TrendAxisLimits(double Left, double Right, double Bottom, double Top);

/// <summary>
/// 趋势图自动坐标范围与纵轴刻度标签计算。不依赖 WPF 与 ScottPlot，可独立单元测试。
/// 解决两类显示缺陷：单点/短数据被默认自动缩放撑成 24 小时横轴；窄量程纵轴刻度标签密集重复。
/// </summary>
public static class TrendAxis
{
    /// <summary>横轴最小显示窗口：30 秒（OADate 单位：天）。</summary>
    public const double MinimumTimeSpanDays = 30d / 86400d;

    /// <summary>
    /// 根据可见采样点计算自动缩放边界：不足最小窗口时居中扩展，两端留白 3%（横轴）/ 8%（纵轴）；
    /// 纵轴跨度不足（恒值或微小波动）时按数值量级强制展开，避免刻度挤在一起。
    /// </summary>
    public static bool TryComputeLimits(IReadOnlyList<(double X, double Y)> points, out TrendAxisLimits limits)
    {
        limits = default;
        ArgumentNullException.ThrowIfNull(points);

        double minX = double.PositiveInfinity;
        double maxX = double.NegativeInfinity;
        double minY = double.PositiveInfinity;
        double maxY = double.NegativeInfinity;
        foreach ((double x, double y) in points)
        {
            if (double.IsNaN(x) || double.IsNaN(y) || double.IsInfinity(x) || double.IsInfinity(y))
            {
                continue;
            }

            minX = Math.Min(minX, x);
            maxX = Math.Max(maxX, x);
            minY = Math.Min(minY, y);
            maxY = Math.Max(maxY, y);
        }

        if (double.IsInfinity(minX) || double.IsInfinity(minY))
        {
            return false;
        }

        double xSpan = maxX - minX;
        if (xSpan < MinimumTimeSpanDays)
        {
            double center = (minX + maxX) / 2;
            minX = center - MinimumTimeSpanDays / 2;
            maxX = center + MinimumTimeSpanDays / 2;
            xSpan = MinimumTimeSpanDays;
        }

        double ySpan = maxY - minY;
        double yScale = Math.Max(Math.Abs(minY), Math.Abs(maxY));
        double minimumYSpan = yScale > 0 ? Math.Max(yScale * 0.002, 1e-6) : 1d;
        if (ySpan < minimumYSpan)
        {
            double center = (minY + maxY) / 2;
            minY = center - minimumYSpan / 2;
            maxY = center + minimumYSpan / 2;
            ySpan = minimumYSpan;
        }

        double xPadding = xSpan * 0.03;
        double yPadding = ySpan * 0.08;
        limits = new TrendAxisLimits(minX - xPadding, maxX + xPadding, minY - yPadding, maxY + yPadding);
        return true;
    }

    /// <summary>
    /// 按当前纵轴跨度动态决定小数位数，保证相邻刻度标签可区分；去掉无意义的尾零，不产生 "-0"。
    /// </summary>
    public static string FormatYLabel(double value, double range)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            return string.Empty;
        }

        if (range <= 0 || double.IsNaN(range) || double.IsInfinity(range))
        {
            range = Math.Abs(value) > 0 ? Math.Abs(value) * 0.01 : 1d;
        }

        int decimals = (int)Math.Ceiling(-Math.Log10(range)) + 1;
        decimals = Math.Clamp(decimals, 0, 6);
        string text = Math.Round(value, decimals)
            .ToString("F" + decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture)
            .TrimEnd('0')
            .TrimEnd('.');
        return text is "" or "-0" or "-" ? "0" : text;
    }
}
