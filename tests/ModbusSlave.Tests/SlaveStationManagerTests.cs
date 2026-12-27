// © 2026 工控菜鸡刘 · ModbusTool · MIT License
using ModbusCore.ModbusDataModel;

namespace ModbusSlave.Tests;

public sealed class SlaveStationManagerTests
{
    [Fact]
    public void RemoveStationReleasesStoreAndAllowsFreshStationWithSameUnitId()
    {
        SlaveStationManager manager = new([1]);
        ModbusDataStore original = manager.GetOrAddStation(1);
        original.WriteHoldingRegisters(0, [0x1234]);

        Assert.True(manager.RemoveStation(1));
        Assert.False(manager.RemoveStation(1));
        Assert.Throws<ObjectDisposedException>(() => original.ReadHoldingRegisters(0, 1));

        // 重新加入同一站号必须得到全新数据区，旧存储不再被销毁列表持有。
        ModbusDataStore replacement = manager.GetOrAddStation(1);
        Assert.NotSame(original, replacement);
        Assert.Equal([(ushort)0], replacement.ReadHoldingRegisters(0, 1));

        manager.Dispose();
    }
}
