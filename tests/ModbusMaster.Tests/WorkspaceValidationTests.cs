// © 2026 工控菜鸡刘 · ModbusTool · MIT License
using ModbusCore.ByteConvert;
using ModbusCore.Common;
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

    [Fact]
    public async Task SemanticInvalidWorkspaceFileIsPreservedOnLoad()
    {
        // 语义非法（端口 70000 / 字节序 99）不得被当作损坏文件移动或覆盖。
        string path = TempWorkspacePath();
        string json = """
        {
          "SchemaVersion": 1,
          "Connection": { "Kind": "Tcp", "Host": "127.0.0.1", "Port": 70000 },
          "Devices": [
            {
              "Name": "站1",
              "UnitId": 1,
              "PollIntervalMs": 1000,
              "ReadBlocks": [
                {
                  "Name": "块",
                  "Function": "ReadHoldingRegisters",
                  "StartAddress": 0,
                  "Quantity": 2,
                  "Points": [ { "Name": "点", "DataType": "UInt16", "ByteOrder": 99 } ]
                }
              ]
            }
          ]
        }
        """;
        string backupDirectory = Path.Combine(Path.GetTempPath(), $"workspace-backup-{Guid.NewGuid():N}");
        try
        {
            await File.WriteAllTextAsync(path, json);
            MasterWorkspaceManager manager = new();
            ConfigValidationException exception = await Assert.ThrowsAsync<ConfigValidationException>(
                () => SafeConfigLoader.LoadOrDefaultAsync(
                    path,
                    async (file, cancellationToken) =>
                    {
                        await manager.LoadAsync(file, cancellationToken);
                        return manager.Current;
                    },
                    () => new MasterWorkspace(),
                    backupDirectory: backupDirectory).AsTask());
            Assert.Contains("TCP 端口必须在 1–65535 之间", exception.Message);
            Assert.True(File.Exists(path));
            Assert.Equal(json, await File.ReadAllTextAsync(path));
            Assert.False(Directory.Exists(backupDirectory) && Directory.GetFiles(backupDirectory).Length > 0);
        }
        finally
        {
            DeleteIfExists(path);
            if (Directory.Exists(backupDirectory))
            {
                Directory.Delete(backupDirectory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task SemanticInvalidByteOrderIsConfigValidationException()
    {
        string path = TempWorkspacePath();
        string json = """
        {
          "SchemaVersion": 1,
          "Connection": { "Kind": "Tcp", "Host": "127.0.0.1", "Port": 502 },
          "Devices": [
            {
              "Name": "站1",
              "UnitId": 1,
              "PollIntervalMs": 1000,
              "ReadBlocks": [
                {
                  "Name": "块",
                  "Function": "ReadHoldingRegisters",
                  "StartAddress": 0,
                  "Quantity": 2,
                  "Points": [ { "Name": "点", "DataType": "UInt16", "ByteOrder": 99 } ]
                }
              ]
            }
          ]
        }
        """;
        try
        {
            await File.WriteAllTextAsync(path, json);
            MasterWorkspaceManager manager = new();
            ConfigValidationException exception = await Assert.ThrowsAsync<ConfigValidationException>(
                () => manager.LoadAsync(path).AsTask());
            Assert.Contains("字节序无效", exception.Message);
            Assert.True(File.Exists(path));
            Assert.Equal(json, await File.ReadAllTextAsync(path));
        }
        finally
        {
            DeleteIfExists(path);
        }
    }

    [Fact]
    public async Task NewerSchemaWorkspaceLoadsReadOnlyAndRefusesSave()
    {
        // §2.4：更高 schemaVersion 由更新版本创建，只读打开且绝不覆盖原文件。
        string path = TempWorkspacePath();
        string snapshotPath = path + ".last";
        try
        {
            MasterWorkspaceManager writer = new();
            writer.New("新版本工作区");
            writer.Current.Devices.Add(CreateValidDevice());
            await writer.SaveAsync(path);
            string original = (await File.ReadAllTextAsync(path))
                .Replace("\"SchemaVersion\": 1", "\"SchemaVersion\": 2", StringComparison.Ordinal);
            Assert.Contains("\"SchemaVersion\": 2", original);
            await File.WriteAllTextAsync(path, original);

            MasterWorkspaceManager manager = new();
            await manager.LoadAsync(path);
            Assert.True(manager.IsReadOnly);
            Assert.Equal(2, manager.Current.SchemaVersion);
            Assert.Single(manager.BuildPollSchedules());

            ConfigValidationException saveException = await Assert.ThrowsAsync<ConfigValidationException>(
                () => manager.SaveAsync(path).AsTask());
            Assert.Contains("只读模式", saveException.Message);
            Assert.Contains("升级", saveException.Message);
            ConfigValidationException snapshotException = await Assert.ThrowsAsync<ConfigValidationException>(
                () => manager.WriteSnapshotAsync(snapshotPath).AsTask());
            Assert.Contains("只读模式", snapshotException.Message);

            Assert.Equal(original, await File.ReadAllTextAsync(path));
            Assert.False(File.Exists(snapshotPath));
            manager.MarkDirty();
            Assert.False(manager.IsDirty);
        }
        finally
        {
            DeleteIfExists(path);
            DeleteIfExists(snapshotPath);
        }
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
            ConfigValidationException exception = await Assert.ThrowsAsync<ConfigValidationException>(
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
