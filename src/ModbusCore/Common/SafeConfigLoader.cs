// © 2026 工控菜鸡刘 · ModbusTool · MIT License
using System.Globalization;
using System.Text.Json;

namespace ModbusCore.Common;

/// <summary>配置加载结果：Recovered 为 true 表示原文件损坏，已备份并回退默认值。</summary>
public sealed record SafeLoadResult<T>(T Value, bool Recovered, string? BackupPath, string? ErrorMessage);

/// <summary>
/// 统一“配置损坏安全加载”管线（Q-01/Q-02/Q-07/Q-08）：
/// 损坏文件先移动到备份目录（本地时间戳），再回退默认值并回调记录日志，避免静默丢失现场或每次启动重复报错。
/// </summary>
public static class SafeConfigLoader
{
    public const string CorruptFileSuffix = ".corrupt-";

    /// <summary>生成损坏文件备份路径：backups/&lt;文件名&gt;.corrupt-&lt;本地时间戳&gt;。</summary>
    public static string CreateBackupPath(string filePath, string? backupDirectory = null, DateTime? localTime = null)
    {
        ArgumentGuard.ThrowIfNullOrWhiteSpace(filePath);
        string fileName = Path.GetFileName(filePath);
        string directory = string.IsNullOrWhiteSpace(backupDirectory)
            ? Path.GetDirectoryName(Path.GetFullPath(filePath)) ?? Directory.GetCurrentDirectory()
            : backupDirectory;
        string stamp = (localTime ?? DateTime.Now).ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
        return Path.Combine(directory, fileName + CorruptFileSuffix + stamp);
    }

    /// <summary>把损坏文件移动到备份目录；文件不存在或移动失败时返回 null（不抛出，保证启动回退不中断）。</summary>
    public static string? TryBackupCorruptFile(string filePath, string? backupDirectory = null)
    {
        try
        {
            if (!File.Exists(filePath))
            {
                return null;
            }

            string backupPath = CreateBackupPath(filePath, backupDirectory);
            string? directory = Path.GetDirectoryName(backupPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.Move(filePath, backupPath);
            return backupPath;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// 加载配置：文件不存在或加载成功直接返回；解析/读取异常时备份原文件并回退默认值。
    /// </summary>
    public static SafeLoadResult<T> LoadOrDefault<T>(
        string filePath,
        Func<string, T> load,
        Func<T> fallback,
        Action<string, Exception, string?>? onRecovered = null,
        string? backupDirectory = null)
    {
        ArgumentGuard.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(load);
        ArgumentNullException.ThrowIfNull(fallback);
        if (!File.Exists(filePath))
        {
            return new SafeLoadResult<T>(fallback(), false, null, null);
        }

        try
        {
            return new SafeLoadResult<T>(load(filePath), false, null, null);
        }
        catch (Exception exception) when (IsRecoverable(exception))
        {
            return Recover(filePath, exception, fallback, onRecovered, backupDirectory);
        }
    }

    /// <summary>异步版本的配置安全加载，语义与 <see cref="LoadOrDefault{T}"/> 一致。</summary>
    public static async ValueTask<SafeLoadResult<T>> LoadOrDefaultAsync<T>(
        string filePath,
        Func<string, CancellationToken, ValueTask<T>> load,
        Func<T> fallback,
        Action<string, Exception, string?>? onRecovered = null,
        string? backupDirectory = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentGuard.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(load);
        ArgumentNullException.ThrowIfNull(fallback);
        if (!File.Exists(filePath))
        {
            return new SafeLoadResult<T>(fallback(), false, null, null);
        }

        try
        {
            T value = await load(filePath, cancellationToken).ConfigureAwait(false);
            return new SafeLoadResult<T>(value, false, null, null);
        }
        catch (Exception exception) when (IsRecoverable(exception))
        {
            return Recover(filePath, exception, fallback, onRecovered, backupDirectory);
        }
    }

    private static SafeLoadResult<T> Recover<T>(
        string filePath,
        Exception exception,
        Func<T> fallback,
        Action<string, Exception, string?>? onRecovered,
        string? backupDirectory)
    {
        string? backupPath = TryBackupCorruptFile(filePath, backupDirectory);
        onRecovered?.Invoke(filePath, exception, backupPath);
        return new SafeLoadResult<T>(fallback(), true, backupPath, exception.Message);
    }

    // 语义校验失败（ConfigValidationException）不是文件损坏：原文件必须保留，交由调用方提示修正。
    private static bool IsRecoverable(Exception exception) =>
        exception is not ConfigValidationException
        && exception is (IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or JsonException
            or NotSupportedException
            or FormatException
            or OverflowException
            or ArgumentException);
}
