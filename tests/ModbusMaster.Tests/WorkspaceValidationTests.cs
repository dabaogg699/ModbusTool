// © 2026 工控菜鸡刘 · ModbusTool · MIT License
using ModbusCore.ByteConvert;
using ModbusCore.ModbusProtocol;

namespace ModbusMaster.Tests;

/// <summary>
/// Q-03/Q-15：主站工作区加载校验左移，连接参数/枚举/站号/倍率均应在打开或保存前拦截并给出中文提示。
/// </summary>
public sealed class WorkspaceValidationTests
{
    [Fact]
    public async Task DefaultWorkspacePassesValidation()
    {
        MasterWorkspaceManager manager = new();
        manager.New("校验基线");
        manager.Current.Devices.Add(CreateValidDevice());

        string path = TempWorkspacePath();
        try
        {
            await manager.SaveAsync(path);
            MasterWorkspaceManager loaded = new();
            await loaded.LoadAsync(path);
            Assert.Single(loaded.Current.Devices);
        }
        finally
        {
            DeleteIfExists(path);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(70000)]
    public async Task TcpPortMustBeInRange(int port)
    {
        await AssertRejectedAsync(
            workspace =>
            {
                workspace.Connection.Kind = MasterConnectionKind.Tcp;
                workspace.Connection.Port = port;
            },
            "TCP 端口必须在 1–65535 之间");
    }

    [Fact]
    public async Task TcpHostCannotBeBlank()
    {
        await AssertRejectedAsync(
            workspace =>
            {
                workspace.Connection.Kind = MasterConnectionKind.Tcp;
                workspace.Connection.Host = "   ";
            },
            "TCP 主机地址不能为空");
    }

    [Fact]
    public async Task SerialSettingsAreValidated()
    {
        await AssertRejectedAsync(
            workspace =>
            {
                workspace.Connection.Kind = MasterConnectionKind.SerialRtu;
                workspace.Connection.Parity = "Invalid";
            },
            "串口校验位或停止位配置无效");
        await AssertRejectedAsync(
            workspace =>
            {
                workspace.Connection.Kind = MasterConnectionKind.SerialRtu;
                workspace.Connection.DataBits = 9;
            },
            "串口数据位必须在 5–8 之间");
        await AssertRejectedAsync(
            workspace =>
            {
                workspace.Connection.Kind = MasterConnectionKind.SerialRtu;
                workspace.Connection.BaudRate = 0;
            },
            "串口波特率必须为正整数");
    }

    [Fact]
    public async Task TimingAndQueueSettingsAreValidated()
    {
        await AssertRejectedAsync(
            workspace => workspace.Connection.ResponseTimeoutMs = 0,
            "响应超时（ms）必须大于 0");
        await AssertRejectedAsync(
            workspace => workspace.Connection.RetryCount = -1,
            "重试次数与重试间隔不能为负数");
        await AssertRejectedAsync(
            workspace => workspace.Connection.FrameIntervalMs = -1,
            "重连间隔与帧间隔不能为负数");
        await AssertRejectedAsync(
            workspace => workspace.Connection.QueueCapacity = 0,
            "命令队列容量必须大于等于 1");
    }

    [Theory]
    [InlineData((byte)0)]
    [InlineData((byte)248)]
    [InlineData((byte)255)]
    public async Task DeviceUnitIdMustBeInOneTo247(byte unitId)
    {
        await AssertRejectedAsync(
            workspace => workspace.Devices[0].UnitId = unitId,
            "站号必须在 1–247 之间");
    }

    [Fact]
    public async Task PollingAndBlockSettingsAreValidated()
    {
        await AssertRejectedAsync(
            workspace => workspace.Devices[0].PollIntervalMs = 0,
            "轮询间隔必须大于等于 1 ms");
        await AssertRejectedAsync(
            workspace => workspace.Devices[0].PollOffsetMs = 60001,
            "轮询偏移必须在 0–60000 ms 之间");
        await AssertRejectedAsync(
            workspace => workspace.Devices[0].ReadBlocks[0].Function = ModbusFunction.WriteMultipleRegisters,
            "功能码不是读取类功能码");
        await AssertRejectedAsync(
            workspace => workspace.Devices[0].ReadBlocks[0].Quantity = 126,
            "地址或数量无效");
    }

    [Fact]
    public async Task PointTypeByteOrderAndScaleAreValidated()
    {
        await AssertRejectedAsync(
            workspace => workspace.Devices[0].ReadBlocks[0].Points[0].ByteOrder = (ModbusByteOrder)99,
            "字节序无效");
        await AssertRejectedAsync(
            workspace => workspace.Devices[0].ReadBlocks[0].Points[0].DataType = (ModbusDataType)99,
            "数据类型无效");
        await AssertRejectedAsync(
            workspace => workspace.Devices[0].ReadBlocks[0].Points[0].Scale = double.NaN,
            "倍率或偏移量必须是有限数值");
        await AssertRejectedAsync(
            workspace => workspace.Devices[0].ReadBlocks[0].Points[0].Offset = double.PositiveInfinity,
            "倍率或偏移量必须是有限数值");
    }

    [Fact]
    public async Task PointGroupNameCannotBeBlank()
    {
        await AssertRejectedAsync(
            workspace => workspace.PointGroups.Add(new MasterPointGroup { Name = " " }),
            "点位分组名称不能为空");
    }

    private static MasterDevice CreateValidDevice() => new()
    {
        Name = "站1",
        UnitId = 1,
        PollIntervalMs = 1000,
        ReadBlocks =
        [
            new MasterReadBlock
            {
                Name = "块",
                Function = ModbusFunction.ReadHoldingRegisters,
                StartAddress = 0,
                Quantity = 2,
                Points = [new MasterDataPoint { Name = "点" }]
            }
        ]
    };

    private static async Task AssertRejectedAsync(Action<MasterWorkspace> mutate, string expectedFragment)
    {
        MasterWorkspaceManager manager = new();
        manager.New("校验测试");
        manager.Current.Devices.Add(CreateValidDevice());
        mutate(manager.Current);

        string path = TempWorkspacePath();
        try
        {
            InvalidDataException exception = await Assert.ThrowsAsync<InvalidDataException>(
                () => manager.SaveAsync(path).AsTask());
            Assert.Contains(expectedFragment, exception.Message);
            Assert.False(File.Exists(path));
        }
        finally
        {
            DeleteIfExists(path);
        }
    }

    private static string TempWorkspacePath() =>
        Path.Combine(Path.GetTempPath(), $"workspace-validation-{Guid.NewGuid():N}.mbwork");

    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }
}
