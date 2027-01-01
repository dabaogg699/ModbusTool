// © 2026 工控菜鸡刘 · ModbusTool · MIT License
using ModbusCore.Common;

namespace ModbusCore.Tests;

public sealed class BackupRetentionTests
{
    [Fact]
    public void CleanupKeepsNewestTwentyAndDeletesExcess()
    {
        string directory = CreateTemporaryDirectory();
        try
        {
            DateTime now = new(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);
            for (int index = 0; index < 25; index++)
            {
                string path = Path.Combine(directory, $"last.mbwork.corrupt-2027010112{index:D2}00");
                File.WriteAllText(path, "x");
                File.SetLastWriteTimeUtc(path, now.AddMinutes(-index));
            }

            BackupCleanupResult result = BackupRetention.Cleanup(directory, maxFileCount: 20, utcNow: now);

            Assert.Equal(5, result.DeletedCount);
            Assert.Equal(0, result.FailedCount);
            Assert.Equal(20, result.RemainingCount);
            Assert.Equal(20, Directory.GetFiles(directory).Length);
            Assert.True(File.Exists(Path.Combine(directory, "last.mbwork.corrupt-20270101120000")));
            Assert.False(File.Exists(Path.Combine(directory, "last.mbwork.corrupt-20270101122400")));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void CleanupDeletesExpiredFilesEvenWithinCount()
    {
        string directory = CreateTemporaryDirectory();
        try
        {
            DateTime now = new(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);
            string expired = Path.Combine(directory, "update-settings.json.corrupt-20250101000000000");
            string recent = Path.Combine(directory, "update-settings.json.corrupt-20261231000000000");
            File.WriteAllText(expired, "old");
            File.WriteAllText(recent, "new");
            File.SetLastWriteTimeUtc(expired, now.AddDays(-400));
            File.SetLastWriteTimeUtc(recent, now.AddDays(-1));

            BackupCleanupResult result = BackupRetention.Cleanup(directory, utcNow: now);

            Assert.Equal(1, result.DeletedCount);
            Assert.Equal(1, result.RemainingCount);
            Assert.False(File.Exists(expired));
            Assert.True(File.Exists(recent));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void UsageAndMissingDirectoryAreSafe()
    {
        string directory = CreateTemporaryDirectory();
        try
        {
            File.WriteAllText(Path.Combine(directory, "a.corrupt-1"), "1234");
            File.WriteAllText(Path.Combine(directory, "b.corrupt-2"), "123456");
            BackupUsage usage = BackupRetention.GetUsage(directory);
            Assert.Equal(2, usage.FileCount);
            Assert.Equal(10, usage.TotalBytes);

            BackupUsage missing = BackupRetention.GetUsage(Path.Combine(directory, "not-exists"));
            Assert.Equal(0, missing.FileCount);
            Assert.Equal(0, missing.TotalBytes);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    private static string CreateTemporaryDirectory()
    {
        string path = Path.Combine(Path.GetTempPath(), $"modbus-backup-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }
}
