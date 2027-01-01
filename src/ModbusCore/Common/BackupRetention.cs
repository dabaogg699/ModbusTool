// © 2026 工控菜鸡刘 · ModbusTool · MIT License
using System.Globalization;

namespace ModbusCore.Common;

/// <summary>备份目录占用统计（仅统计损坏配置备份文件）。</summary>
public sealed record BackupUsage(int FileCount, long TotalBytes);

/// <summary>备份清理结果。</summary>
public sealed record BackupCleanupResult(
    int DeletedCount,
    int RemainingCount,
    long RemainingBytes,
    int FailedCount);

/// <summary>
/// 损坏配置备份（backups/*.corrupt-*）统一保留策略：
/// 只处理匹配 "*.corrupt-*" 的文件，绝不触碰用户手动放入的其他文件；
/// 保留最近 <see cref="DefaultMaxFileCount"/> 个文件，且超过 <see cref="DefaultMaxAge"/> 的文件优先清理；
/// 排序与过期判断优先使用文件名内时间戳（复制/同步会改写修改时间），缺失时回退到 LastWriteTimeUtc。
/// </summary>
public static class BackupRetention
{
    public const int DefaultMaxFileCount = 20;

    public static readonly TimeSpan DefaultMaxAge = TimeSpan.FromDays(90);

    private const string BackupSearchPattern = "*" + SafeConfigLoader.CorruptFileSuffix + "*";

    private const string TimestampFormat = "yyyyMMddHHmmssfff";

    /// <summary>读取目录中损坏配置备份的文件数与总字节数；目录不存在或不可读时返回 0。</summary>
    public static BackupUsage GetUsage(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
        {
            return new BackupUsage(0, 0);
        }

        try
        {
            int count = 0;
            long bytes = 0;
            foreach (FileInfo file in new DirectoryInfo(directory).EnumerateFiles(
                         BackupSearchPattern,
                         SearchOption.TopDirectoryOnly))
            {
                count++;
                bytes += file.Length;
            }

            return new BackupUsage(count, bytes);
        }
        catch (Exception)
        {
            return new BackupUsage(0, 0);
        }
    }

    /// <summary>
    /// 按“最多保留 N 个且不超过最长保留天数”清理损坏配置备份；删除失败的单个文件不中断其余清理。
    /// </summary>
    public static BackupCleanupResult Cleanup(
        string directory,
        int maxFileCount = DefaultMaxFileCount,
        TimeSpan? maxAge = null,
        DateTime? utcNow = null)
    {
        if (maxFileCount < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxFileCount));
        }

        TimeSpan ageLimit = maxAge ?? DefaultMaxAge;
        if (ageLimit < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(maxAge));
        }

        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
        {
            return new BackupCleanupResult(0, 0, 0, 0);
        }

        DateTime now = utcNow ?? DateTime.UtcNow;
        DateTime cutoff = now - ageLimit;
        List<FileInfo> files = [];
        try
        {
            files = new DirectoryInfo(directory)
                .EnumerateFiles(BackupSearchPattern, SearchOption.TopDirectoryOnly)
                .OrderByDescending(GetBackupTimestampUtc)
                .ThenByDescending(file => file.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception)
        {
            return new BackupCleanupResult(0, 0, 0, 0);
        }

        int deleted = 0;
        int failed = 0;
        for (int index = 0; index < files.Count; index++)
        {
            FileInfo file = files[index];
            bool beyondCount = index >= maxFileCount;
            bool tooOld = GetBackupTimestampUtc(file) < cutoff;
            if (!beyondCount && !tooOld)
            {
                continue;
            }

            try
            {
                file.Delete();
                deleted++;
            }
            catch (Exception)
            {
                failed++;
            }
        }

        BackupUsage usage = GetUsage(directory);
        return new BackupCleanupResult(deleted, usage.FileCount, usage.TotalBytes, failed);
    }

    private static DateTime GetBackupTimestampUtc(FileInfo file)
    {
        string name = file.Name;
        int marker = name.LastIndexOf(SafeConfigLoader.CorruptFileSuffix, StringComparison.OrdinalIgnoreCase);
        if (marker >= 0)
        {
            string suffix = name[(marker + SafeConfigLoader.CorruptFileSuffix.Length)..];
            if (DateTime.TryParseExact(
                    suffix,
                    TimestampFormat,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeLocal,
                    out DateTime localTime))
            {
                return localTime.ToUniversalTime();
            }
        }

        return file.LastWriteTimeUtc;
    }
}
