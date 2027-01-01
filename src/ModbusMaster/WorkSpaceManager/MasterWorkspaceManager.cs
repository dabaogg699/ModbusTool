// © 2026 工控菜鸡刘 · ModbusTool · MIT License
using System.Text.Json;
using System.Text.Json.Serialization;
using ModbusCore.ByteConvert;
using ModbusCore.Common;
using ModbusCore.ModbusProtocol;

namespace ModbusMaster;

public sealed class MasterWorkspaceManager
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };
    private readonly object _sync = new();
    private MasterWorkspace _current = new();

    public MasterWorkspace Current
    {
        get
        {
            lock (_sync)
            {
                return _current;
            }
        }
        private set
        {
            lock (_sync)
            {
                _current = value;
            }
        }
    }

    public string? FilePath { get; private set; }

    /// <summary>以只读模式打开（文件由更新版本创建，schemaVersion 高于当前支持）：可查看，禁止保存/覆盖。</summary>
    public bool IsReadOnly { get; private set; }

    public LegacyMasterConfiguration? ImportedLegacyConfiguration { get; private set; }

    public IReadOnlyList<MasterWorkspace> ImportedWorkspaces => ImportedLegacyConfiguration?.Workspaces ?? [];

    public bool IsDirty { get; private set; } = true;

    public event EventHandler? WorkspaceChanged;

    public MasterWorkspaceManager()
    {
    }

    /// <summary>从 JSON 流反序列化工作区（供内置默认模板等只读资源使用），不校验完整性时按 Validate 执行。</summary>
    public static async ValueTask<MasterWorkspace?> DeserializeWorkspaceAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        MasterWorkspace workspace = await JsonSerializer.DeserializeAsync<MasterWorkspace>(
            stream, SerializerOptions, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidDataException("工作区文件为空。");
        Validate(workspace);
        return workspace;
    }

    public void New(string name = "新建工作区")
    {
        Current = new MasterWorkspace { Name = name };
        FilePath = null;
        IsReadOnly = false;
        ImportedLegacyConfiguration = null;
        IsDirty = true;
        WorkspaceChanged?.Invoke(this, EventArgs.Empty);
    }

    public void MarkDirty()
    {
        if (IsReadOnly)
        {
            return;
        }

        IsDirty = true;
        WorkspaceChanged?.Invoke(this, EventArgs.Empty);
    }

    public async ValueTask LoadAsync(string filePath, CancellationToken cancellationToken = default)
    {
        ArgumentGuard.ThrowIfNullOrWhiteSpace(filePath);
        await using FileStream stream = File.OpenRead(filePath);
        using JsonDocument document = await JsonDocument.ParseAsync(
            stream,
            cancellationToken: cancellationToken).ConfigureAwait(false);
        if (LegacyMasterConfigMigrator.IsLegacy(document.RootElement))
        {
            LegacyMasterConfiguration legacy = LegacyMasterConfigMigrator.Migrate(document.RootElement);
            MasterWorkspace current = legacy.Workspaces[0];
            Validate(current);
            Current = current;
            IsReadOnly = false;
            ImportedLegacyConfiguration = legacy;
            FilePath = null;
            IsDirty = true;
        }
        else
        {
            MasterWorkspace workspace = document.RootElement.Deserialize<MasterWorkspace>(SerializerOptions)
                ?? throw new InvalidDataException("工作区文件为空。");
            bool readOnly = SchemaVersionSupport.IsNewer(workspace.SchemaVersion);
            Validate(workspace, allowNewerSchema: readOnly);
            Current = workspace;
            IsReadOnly = readOnly;
            ImportedLegacyConfiguration = null;
            FilePath = Path.GetFullPath(filePath);
            IsDirty = false;
        }

        WorkspaceChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ActivateImportedWorkspace(MasterWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        if (!ImportedWorkspaces.Contains(workspace))
        {
            throw new ArgumentException("The workspace does not belong to the imported legacy configuration.", nameof(workspace));
        }

        Validate(workspace);
        Current = workspace;
        FilePath = null;
        IsDirty = true;
        WorkspaceChanged?.Invoke(this, EventArgs.Empty);
    }

    public MasterWorkspace CloneCurrent()
    {
        string json = JsonSerializer.Serialize(Current, SerializerOptions);
        MasterWorkspace clone = JsonSerializer.Deserialize<MasterWorkspace>(json, SerializerOptions)
            ?? throw new InvalidDataException("无法复制当前工作区。");
        foreach (MasterDevice device in clone.Devices)
        {
            device.Id = Guid.NewGuid();
            foreach (MasterReadBlock block in device.ReadBlocks)
            {
                block.Id = Guid.NewGuid();
                foreach (MasterDataPoint point in block.Points)
                {
                    point.Id = Guid.NewGuid();
                }
            }
        }

        return clone;
    }

    public void LoadModel(MasterWorkspace workspace, bool markDirty = true)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        Validate(workspace);
        Current = workspace;
        IsReadOnly = false;
        FilePath = null;
        ImportedLegacyConfiguration = null;
        IsDirty = markDirty;
        WorkspaceChanged?.Invoke(this, EventArgs.Empty);
    }

    public async ValueTask SaveAsync(
        string? filePath = null,
        CancellationToken cancellationToken = default)
    {
        string? targetPath = filePath ?? FilePath;
        ArgumentGuard.ThrowIfNullOrWhiteSpace(targetPath);
        ThrowIfReadOnly();
        Validate(Current);
        string fullPath = Path.GetFullPath(targetPath);
        await WriteWorkspaceAsync(fullPath, cancellationToken).ConfigureAwait(false);
        FilePath = fullPath;
        IsDirty = false;
        WorkspaceChanged?.Invoke(this, EventArgs.Empty);
    }

    public async ValueTask WriteSnapshotAsync(string filePath, CancellationToken cancellationToken = default)
    {
        ArgumentGuard.ThrowIfNullOrWhiteSpace(filePath);
        ThrowIfReadOnly();
        Validate(Current);
        await WriteWorkspaceAsync(Path.GetFullPath(filePath), cancellationToken).ConfigureAwait(false);
    }

    private void ThrowIfReadOnly()
    {
        if (!IsReadOnly)
        {
            return;
        }

        throw new ConfigValidationException(
            $"当前工作区以只读模式打开（该工作区由更新版本创建，schemaVersion={Current.SchemaVersion}，当前仅支持 {SchemaVersionSupport.CurrentVersion}）；不能保存或覆盖原文件，请升级 ModbusTool 到更新版本后再保存。");
    }

    private async ValueTask WriteWorkspaceAsync(string fullPath, CancellationToken cancellationToken)
    {
        string? directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string temporaryPath = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (FileStream stream = new(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                4096,
                FileOptions.Asynchronous))
            {
                await JsonSerializer.SerializeAsync(
                    stream,
                    Current,
                    SerializerOptions,
                    cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            File.Move(temporaryPath, fullPath, true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    public IReadOnlyList<PollSchedule> BuildPollSchedules()
    {
        MasterWorkspace workspace = Current;
        Validate(workspace, allowNewerSchema: IsReadOnly);
        List<PollSchedule> schedules = [];
        foreach (MasterDevice device in workspace.Devices.Where(device => device.Enabled))
        {
            foreach (MasterReadBlock block in device.ReadBlocks)
            {
                schedules.Add(new PollSchedule
                {
                    DeviceId = device.Id,
                    BlockId = block.Id,
                    UnitId = device.UnitId,
                    Request = ModbusRequest.CreateRead(block.Function, block.StartAddress, block.Quantity),
                    Interval = TimeSpan.FromMilliseconds(device.PollIntervalMs),
                    StartDelay = TimeSpan.FromMilliseconds(device.PollOffsetMs),
                    Block = block
                });
            }
        }

        return schedules;
    }

    private static void Validate(MasterWorkspace workspace, bool allowNewerSchema = false)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        SchemaVersionSupport.EnsureSupported(workspace.SchemaVersion, "主站工作区", allowNewer: allowNewerSchema);

        ValidateConnection(workspace.Connection);

        foreach (MasterPointGroup group in workspace.PointGroups ?? [])
        {
            if (string.IsNullOrWhiteSpace(group.Name))
            {
                throw new ConfigValidationException("点位分组名称不能为空。");
            }
        }

        foreach (MasterDevice device in workspace.Devices ?? [])
        {
            if (device.UnitId is 0 or > 247)
            {
                throw new ConfigValidationException($"设备“{device.Name}”的站号必须在 1–247 之间。");
            }

            if (device.PollIntervalMs < 1)
            {
                throw new ConfigValidationException($"设备“{device.Name}”的轮询间隔必须大于等于 1 ms。");
            }

            if (device.PollOffsetMs is < 0 or > 60000)
            {
                throw new ConfigValidationException($"设备“{device.Name}”的轮询偏移必须在 0–60000 ms 之间。");
            }

            foreach (MasterReadBlock block in device.ReadBlocks ?? [])
            {
                if (block.Function is not (ModbusFunction.ReadCoils
                    or ModbusFunction.ReadDiscreteInputs
                    or ModbusFunction.ReadHoldingRegisters
                    or ModbusFunction.ReadInputRegisters))
                {
                    throw new ConfigValidationException($"读取块“{block.Name}”的功能码不是读取类功能码。");
                }

                try
                {
                    _ = ModbusRequest.CreateRead(block.Function, block.StartAddress, block.Quantity);
                }
                catch (ModbusProtocolException exception)
                {
                    throw new ConfigValidationException($"读取块“{block.Name}”的地址或数量无效：{exception.Message}", exception);
                }

                bool isRegisterBlock = block.Function is ModbusFunction.ReadHoldingRegisters
                    or ModbusFunction.ReadInputRegisters;
                if (!isRegisterBlock && block.Points is { Count: > 0 })
                {
                    throw new ConfigValidationException("数值点位只能添加到保持寄存器或输入寄存器读取块。");
                }

                foreach (MasterDataPoint point in block.Points ?? [])
                {
                    if (!Enum.IsDefined(point.DataType))
                    {
                        throw new ConfigValidationException($"点位“{point.Name}”的数据类型无效。");
                    }

                    if (!Enum.IsDefined(point.ByteOrder))
                    {
                        throw new ConfigValidationException($"点位“{point.Name}”的字节序无效。");
                    }

                    if (!double.IsFinite(point.Scale) || !double.IsFinite(point.Offset))
                    {
                        throw new ConfigValidationException($"点位“{point.Name}”的倍率或偏移量必须是有限数值。");
                    }

                    int registerCount = RegisterConverter.GetRegisterCount(point.DataType);
                    if (point.AddressOffset + registerCount > block.Quantity)
                    {
                        throw new ConfigValidationException($"点位“{point.Name}”超出所属读取块的寄存器范围。");
                    }
                }
            }
        }
    }

    private static void ValidateConnection(MasterConnectionSettings? connection)
    {
        if (connection is null)
        {
            throw new ConfigValidationException("工作区缺少连接配置。");
        }

        if (!Enum.IsDefined(connection.Kind))
        {
            throw new ConfigValidationException("连接类型无效。");
        }

        if (connection.Kind == MasterConnectionKind.Tcp)
        {
            if (string.IsNullOrWhiteSpace(connection.Host))
            {
                throw new ConfigValidationException("TCP 主机地址不能为空。");
            }

            if (connection.Port is < 1 or > 65535)
            {
                throw new ConfigValidationException("TCP 端口必须在 1–65535 之间。");
            }
        }
        else
        {
            if (string.IsNullOrWhiteSpace(connection.PortName))
            {
                throw new ConfigValidationException("串口名称不能为空。");
            }

            if (connection.BaudRate <= 0)
            {
                throw new ConfigValidationException("串口波特率必须为正整数。");
            }

            if (connection.DataBits is < 5 or > 8)
            {
                throw new ConfigValidationException("串口数据位必须在 5–8 之间。");
            }

            string[] parities = ["None", "Even", "Odd", "Mark", "Space"];
            string[] stopBits = ["None", "One", "OnePointFive", "Two"];
            if (!parities.Contains(connection.Parity, StringComparer.OrdinalIgnoreCase)
                || !stopBits.Contains(connection.StopBits, StringComparer.OrdinalIgnoreCase))
            {
                throw new ConfigValidationException("串口校验位或停止位配置无效。");
            }
        }

        if (connection.ResponseTimeoutMs <= 0)
        {
            throw new ConfigValidationException("响应超时（ms）必须大于 0。");
        }

        if (connection.RetryCount < 0 || connection.RetryDelayMs < 0)
        {
            throw new ConfigValidationException("重试次数与重试间隔不能为负数。");
        }

        if (connection.ReconnectDelayMs < 0 || connection.FrameIntervalMs < 0)
        {
            throw new ConfigValidationException("重连间隔与帧间隔不能为负数。");
        }

        if (connection.QueueCapacity < 1)
        {
            throw new ConfigValidationException("命令队列容量必须大于等于 1。");
        }
    }
}
