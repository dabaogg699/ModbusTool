// © 2026 工控菜鸡刘 · ModbusTool · MIT License
using System.Text.Json;
using ModbusCore.Common;

namespace ModbusCore.Tests;

/// <summary>
/// Q-01/Q-02/Q-07/Q-08：统一配置损坏安全加载管线回归测试。
/// </summary>
public sealed class SafeConfigLoaderTests
{
    private sealed class SampleConfig
    {
        public string Name { get; set; } = string.Empty;
        public int Port { get; set; } = 502;
    }

    [Fact]
    public void MissingFileReturnsFallbackWithoutRecovery()
    {
        string root = CreateTempDirectory();
        try
        {
            string path = Path.Combine(root, "missing.json");
            bool callbackCalled = false;

            SafeLoadResult<SampleConfig> result = SafeConfigLoader.LoadOrDefault(
                path,
                file => JsonSerializer.Deserialize<SampleConfig>(File.ReadAllText(file))!,
                () => new SampleConfig { Name = "默认" },
                (_, _, _) => callbackCalled = true,
                Path.Combine(root, "backups"));

            Assert.False(result.Recovered);
            Assert.Null(result.BackupPath);
            Assert.Null(result.ErrorMessage);
            Assert.Equal("默认", result.Value.Name);
            Assert.False(callbackCalled);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void CorruptFileIsBackedUpToBackupDirectoryAndFallbackReturned()
    {
        string root = CreateTempDirectory();
        try
        {
            string path = Path.Combine(root, "slave-config.json");
            string backupDirectory = Path.Combine(root, "backups");
            File.WriteAllText(path, "not-json");
            string? reportedPath = null;
            string? reportedBackup = null;
            Exception? reportedException = null;

            SafeLoadResult<SampleConfig> result = SafeConfigLoader.LoadOrDefault(
                path,
                file => JsonSerializer.Deserialize<SampleConfig>(File.ReadAllText(file))!,
                () => new SampleConfig { Name = "默认" },
                (file, exception, backup) =>
                {
                    reportedPath = file;
                    reportedBackup = backup;
                    reportedException = exception;
                },
                backupDirectory);

            Assert.True(result.Recovered);
            Assert.Equal("默认", result.Value.Name);
            Assert.False(File.Exists(path));
            Assert.NotNull(result.BackupPath);
            Assert.True(File.Exists(result.BackupPath));
            Assert.Equal(backupDirectory, Path.GetDirectoryName(result.BackupPath));
            Assert.StartsWith("slave-config.json.corrupt-", Path.GetFileName(result.BackupPath));
            Assert.Equal("not-json", File.ReadAllText(result.BackupPath));
            Assert.Equal(path, reportedPath);
            Assert.Equal(result.BackupPath, reportedBackup);
            Assert.NotNull(reportedException);
            Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task AsyncLoadRecoversCorruptFile()
    {
        string root = CreateTempDirectory();
        try
        {
            string path = Path.Combine(root, "update-settings.json");
            string backupDirectory = Path.Combine(root, "backups");
            File.WriteAllText(path, "{ broken");

            SafeLoadResult<SampleConfig> result = await SafeConfigLoader.LoadOrDefaultAsync(
                path,
                async (file, cancellationToken) =>
                {
                    string json = await File.ReadAllTextAsync(file, cancellationToken);
                    return JsonSerializer.Deserialize<SampleConfig>(json)!;
                },
                () => new SampleConfig { Name = "默认" },
                backupDirectory: backupDirectory);

            Assert.True(result.Recovered);
            Assert.Equal("默认", result.Value.Name);
            Assert.NotNull(result.BackupPath);
            Assert.True(File.Exists(result.BackupPath));
            Assert.Equal(backupDirectory, Path.GetDirectoryName(result.BackupPath));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void InvalidDataExceptionIsRecoveredButUnexpectedExceptionPropagates()
    {
        string root = CreateTempDirectory();
        try
        {
            string path = Path.Combine(root, "config.json");
            File.WriteAllText(path, "{}");

            SafeLoadResult<SampleConfig> recovered = SafeConfigLoader.LoadOrDefault(
                path,
                _ => throw new InvalidDataException("版本无效"),
                () => new SampleConfig { Name = "默认" },
                backupDirectory: Path.Combine(root, "backups"));
            Assert.True(recovered.Recovered);
            Assert.Equal("默认", recovered.Value.Name);
            Assert.False(File.Exists(path));

            File.WriteAllText(path, "{}");
            Assert.Throws<InvalidOperationException>(() => SafeConfigLoader.LoadOrDefault(
                path,
                _ => throw new InvalidOperationException("非配置异常"),
                () => new SampleConfig(),
                backupDirectory: Path.Combine(root, "backups")));
            Assert.True(File.Exists(path));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ConfigValidationExceptionIsNotTreatedAsCorruption()
    {
        string root = CreateTempDirectory();
        try
        {
            string path = Path.Combine(root, "slave-config.json");
            string backupDirectory = Path.Combine(root, "backups");
            const string json = "{\"Port\":70000}";
            File.WriteAllText(path, json);
            bool callbackCalled = false;

            Assert.Throws<ConfigValidationException>(() => SafeConfigLoader.LoadOrDefault(
                path,
                _ => throw new ConfigValidationException("TCP 端口必须在 1–65535 之间"),
                () => new SampleConfig { Name = "默认" },
                (_, _, _) => callbackCalled = true,
                backupDirectory));

            Assert.True(File.Exists(path));
            Assert.Equal(json, File.ReadAllText(path));
            Assert.False(callbackCalled);
            Assert.False(Directory.Exists(backupDirectory) && Directory.GetFiles(backupDirectory).Length > 0);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void CreateBackupPathUsesLocalTimestampAndFileName()
    {
        string source = Path.Combine("C:\\data", "last.mbwork");
        string backup = SafeConfigLoader.CreateBackupPath(
            source,
            "C:\\backups",
            new DateTime(2026, 12, 27, 15, 4, 5, 678));

        Assert.Equal(Path.Combine("C:\\backups", "last.mbwork.corrupt-20261227150405678"), backup);
    }

    [Fact]
    public async Task AtomicFileWritesAndLeavesNoTemporaryFile()
    {
        string root = CreateTempDirectory();
        try
        {
            string path = Path.Combine(root, "settings.json");
            await AtomicFile.WriteAllTextAsync(path, "first");
            await AtomicFile.WriteAllTextAsync(path, "second");

            Assert.Equal("second", await File.ReadAllTextAsync(path));
            Assert.Empty(Directory.GetFiles(root, "*.tmp"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string CreateTempDirectory()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"modbus-safeconfig-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        return directory;
    }
}
