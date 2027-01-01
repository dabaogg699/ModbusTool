// © 2026 工控菜鸡刘 · ModbusTool · MIT License
namespace ModbusCore.Common;

/// <summary>
/// 进程级单实例守卫：按应用名 + 用户范围（SID）创建会话级（Local）命名 Mutex。
/// 主站与从站使用不同应用名，可同时运行；同一程序的第二实例会被拒绝，
/// 避免两个进程并发写 %APPDATA% 下的工作区、配置与数据文件。
/// </summary>
public sealed class SingleInstanceGuard : IDisposable
{
    private readonly Mutex? _mutex;
    private bool _disposed;

    private SingleInstanceGuard(string instanceName, bool isFirstInstance, string? warning, Mutex? mutex = null)
    {
        InstanceName = instanceName;
        IsFirstInstance = isFirstInstance;
        Warning = warning;
        _mutex = mutex;
    }

    /// <summary>逻辑实例名（不含 Local\ 前缀），便于日志定位。</summary>
    public string InstanceName { get; }

    /// <summary>是否成功成为当前用户/会话内的首个实例。</summary>
    public bool IsFirstInstance { get; }

    /// <summary>极少数创建失败/降级说明；正常时为 null。</summary>
    public string? Warning { get; }

    public static SingleInstanceGuard TryAcquire(string applicationKey, string userScope)
    {
        ArgumentGuard.ThrowIfNullOrWhiteSpace(applicationKey);
        ArgumentGuard.ThrowIfNullOrWhiteSpace(userScope);
        string baseName = $"ModbusTool.{Sanitize(applicationKey)}.{Sanitize(userScope)}";
        string localName = "Local\\" + baseName;
        try
        {
            Mutex mutex = new(true, localName, out bool createdNew);
            if (!createdNew)
            {
                mutex.Dispose();
                return new SingleInstanceGuard(baseName, false, null);
            }

            return new SingleInstanceGuard(baseName, true, null, mutex);
        }
        catch (UnauthorizedAccessException)
        {
            // 同名互斥已存在但当前完整性级别无权打开（如已有管理员实例），视为已在运行。
            return new SingleInstanceGuard(baseName, false, null);
        }
        catch (Exception exception)
        {
            return new SingleInstanceGuard(
                baseName,
                true,
                $"会话级单实例互斥创建失败，已跳过单实例保护：{exception.Message}");
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_mutex is null)
        {
            return;
        }

        try
        {
            _mutex.ReleaseMutex();
        }
        catch (Exception)
        {
            // 非持有线程或已释放：忽略，最终以 Dispose 关闭句柄。
        }
        finally
        {
            try
            {
                _mutex.Dispose();
            }
            catch (Exception)
            {
            }
        }
    }

    private static string Sanitize(string value)
    {
        System.Text.StringBuilder builder = new(value.Length);
        foreach (char character in value.Trim())
        {
            builder.Append(char.IsLetterOrDigit(character) || character is '-' or '_' or '.'
                ? character
                : '_');
        }

        return builder.Length == 0 ? "default" : builder.ToString();
    }
}
