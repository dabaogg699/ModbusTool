// © 2026 工控菜鸡刘 · ModbusTool · MIT License
using ModbusCore.ModbusDataModel;
using ModbusCore.ModbusProtocol;
using ModbusTool.App.Controls;
using ModbusTool.App.ViewModels;

namespace ModbusMaster.Tests;

public sealed class G13VisualFixTests
{
    private const double OneSecond = 1d / 86400d;

    [Fact]
    public void SingleTrendPointUsesBoundedWindowInsteadOfWholeDay()
    {
        double x = new DateTime(2026, 12, 20, 12, 0, 0).ToOADate();
        Assert.True(TrendAxis.TryComputeLimits([(x, 5678d)], out TrendAxisLimits limits));

        double span = limits.Right - limits.Left;
        // 修复前 ScottPlot 对单个点默认 ±0.5 天（约 24 小时）窗口；修复后最小 30 秒并留 3% 边距。
        Assert.InRange(span, TrendAxis.MinimumTimeSpanDays, TrendAxis.MinimumTimeSpanDays * 1.2);
        Assert.True(limits.Left < x && x < limits.Right);
        Assert.True(limits.Bottom < 5678d && 5678d < limits.Top);
    }

    [Fact]
    public void ShortTrendSeriesKeepsMinimumWindowAndIncludesAllPoints()
    {
        double x0 = new DateTime(2026, 12, 20, 12, 0, 0).ToOADate();
        double x1 = x0 + 2 * OneSecond;
        Assert.True(TrendAxis.TryComputeLimits([(x0, 1d), (x1, 2d)], out TrendAxisLimits limits));

        Assert.InRange(limits.Right - limits.Left, TrendAxis.MinimumTimeSpanDays, TrendAxis.MinimumTimeSpanDays * 1.2);
        Assert.True(limits.Left < x0 && x1 < limits.Right);
    }

    [Fact]
    public void LongTrendSeriesCoversDataWithSmallPadding()
    {
        double x0 = 45000d;
        double x1 = x0 + 3600 * OneSecond;
        Assert.True(TrendAxis.TryComputeLimits([(x0, 0d), (x1, 100d)], out TrendAxisLimits limits));

        double xSpan = limits.Right - limits.Left;
        Assert.InRange(xSpan, 3600 * OneSecond, 3600 * OneSecond * 1.1);
        Assert.True(limits.Bottom < 0d && limits.Top > 100d);
    }

    [Fact]
    public void NarrowValueRangeExpandsAndRejectsInvalidPoints()
    {
        double x = 45000d;
        Assert.True(TrendAxis.TryComputeLimits([(x, 5678.0d), (x + OneSecond, 5678.0002d)], out TrendAxisLimits limits));
        // 窄量程被强制展开到数值量级的 0.2%，再加 8% 留白，避免刻度堆叠。
        Assert.True(limits.Top - limits.Bottom >= 5678d * 0.002);
        Assert.True(limits.Bottom < 5678.0d && limits.Top > 5678.0002d);

        Assert.False(TrendAxis.TryComputeLimits([], out _));
        Assert.False(TrendAxis.TryComputeLimits([(x, double.NaN), (x, double.PositiveInfinity)], out _));
    }

    [Fact]
    public void YAxisLabelsUseEnoughPrecisionAndNeverShowNegativeZero()
    {
        Assert.Equal("5678", TrendAxis.FormatYLabel(5678d, 12d));
        Assert.Equal("5678.0002", TrendAxis.FormatYLabel(5678.0002d, 0.0004d));
        Assert.NotEqual(TrendAxis.FormatYLabel(5678.0002d, 0.0004d), TrendAxis.FormatYLabel(5678.0004d, 0.0004d));
        Assert.Equal("0", TrendAxis.FormatYLabel(-0.00001d, 10d));
        Assert.Equal("0", TrendAxis.FormatYLabel(0d, 0d));
        Assert.Equal(string.Empty, TrendAxis.FormatYLabel(double.NaN, 1d));
    }

    [Fact]
    public void RecoveryMessageIsProducedOnlyOnceAfterError()
    {
        MasterConnectionStatus status = new();
        Assert.False(status.ErrorActive);
        Assert.Null(status.BuildRecoveryMessage(true, 1, TimeSpan.FromMilliseconds(0.4)));

        status.MarkError();
        Assert.True(status.ErrorActive);
        string? recovery = status.BuildRecoveryMessage(true, 1, TimeSpan.FromMilliseconds(0.4));
        Assert.NotNull(recovery);
        Assert.Contains("轮询通信已恢复", recovery);
        Assert.Contains("站号 1", recovery);
        Assert.False(status.ErrorActive);
        Assert.Null(status.BuildRecoveryMessage(true, 1, TimeSpan.FromMilliseconds(0.4)));

        status.MarkError();
        Assert.Contains("手动通信已恢复", status.BuildRecoveryMessage(false, 2, TimeSpan.FromMilliseconds(3.2)));

        status.MarkError();
        status.Reset();
        Assert.Null(status.BuildRecoveryMessage(true, 1, TimeSpan.FromMilliseconds(1)));
    }

    [Fact]
    public void RemoteWriteRangeMapsWriteFunctionsOnly()
    {
        Assert.True(RemoteWriteRange.TryCreate(ModbusRequest.CreateWriteSingleRegister(10, 4321), out RemoteWriteRange single));
        Assert.Equal(ModbusDataArea.HoldingRegisters, single.Area);
        Assert.True(single.Contains(10));
        Assert.False(single.Contains(11));

        Assert.True(RemoteWriteRange.TryCreate(ModbusRequest.CreateWriteMultipleRegisters(10, [1, 2, 3]), out RemoteWriteRange registers));
        Assert.Equal(ModbusDataArea.HoldingRegisters, registers.Area);
        Assert.Equal(3, registers.Count);
        Assert.True(registers.Contains(10) && registers.Contains(12));
        Assert.False(registers.Contains(13));

        Assert.True(RemoteWriteRange.TryCreate(ModbusRequest.CreateWriteSingleCoil(5, true), out RemoteWriteRange coil));
        Assert.Equal(ModbusDataArea.Coils, coil.Area);
        Assert.True(coil.Contains(5));

        Assert.True(RemoteWriteRange.TryCreate(ModbusRequest.CreateWriteMultipleCoils(6, [true, false, true, true]), out RemoteWriteRange coils));
        Assert.Equal(ModbusDataArea.Coils, coils.Area);
        Assert.Equal(4, coils.Count);

        Assert.False(RemoteWriteRange.TryCreate(ModbusRequest.CreateRead(ModbusFunction.ReadHoldingRegisters, 0, 10), out _));
        Assert.False(RemoteWriteRange.TryCreate(null, out _));
    }
}
