// © 2026 工控菜鸡刘 · ModbusTool · MIT License
namespace ModbusCore.Common;

/// <summary>
/// 进程级单实例守卫：按应用名 + 用户范围（SID）创建命名 Mutex。
/// 优先获取会话级（Local）与全局（Global）互斥；Global 权限不足时降级为会话级，
/// 从而避免同一用户重复启动同一程序并发写 %APPDATA% 数据，同时允许主站与从站各自运行。
/// </summary>
public sealed class SingleInstanceGuard : IDisposable
{
    private readonly List<Mutex> _mutexes = [];
    private bool _disposed;

    private SingleInstanceGuard(string instanceName, bool isFirstInstance, string? warning)
    {
        InstanceName = instanceName;
        IsFirstInstance = isFirstInstance;
        Warning = warning;
    }

    private SingleInstanceGuard(string instanceName, bool isFirstInstance, string? warning, List<Mutex> owned)
        : this(instanceName, isFirstInstance, warning)
    {
        _mutexes.AddRange(owned);
    }

    /// <summary>逻辑实例名（不含 Local\/Global\ 前缀），便于日志定位。</summary>
    public string InstanceName { get; }

    /// <summary>是否成功成为当前用户范围内的首个实例。</summary>
    public bool IsFirstInstance { get; }

    /// <summary>降级/创建失败说明；正常时为 null。</summary>
    public string? Warning { get; }

    public static SingleInstanceGuard TryAcquire(
        string applicationKey,
        string userScope,
        bool includeGlobalScope = true)
    {
        ArgumentGuard.ThrowIfNullOrWhiteSpace(applicationKey);
        ArgumentGuard.ThrowIfNullOrWhiteSpace(userScope);
        string baseName = $"ModbusTool.{Sanitize(applicationKey)}.{Sanitize(userScope)}";
        string localName = "Local\\" + baseName;
        Mutex local;
        bool localCreated;
        try
        {
            local = new Mutex(true, localName, out localCreated);
        }
        catch (UnauthorizedAccessException)
        {
            // 同名会话级互斥已存在但当前完整性级别无权打开（如已有管理员实例），视为已在运行。
            return new SingleInstanceGuard(baseName, false, null);
        }
        catch (Exception exception)
        {
            return new SingleInstanceGuard(
                baseName,
                true,
                $"会话级单实例互斥创建失败，已跳过单实例保护：{exception.Message}");
        }

        if (!localCreated)
        {
            local.Dispose();
            return new SingleInstanceGuard(baseName, false, null);
        }

        List<Mutex> owned = [local];
        string? warning = null;
        if (includeGlobalScope)
        {
            string globalName = "Global\\" + baseName;
            try
            {
                Mutex global = new(true, globalName, out bool globalCreated);
                if (globalCreated)
                {
                    owned.Add(global);
                }
                else
                {
                    global.Dispose();
                    ReleaseOwned(owned);
                    return new SingleInstanceGuard(baseName, false, null);
                }
            }
            catch (UnauthorizedAccessException)
            {
                // 已存在但无权打开 → 视为已有实例；确实不存在且系统禁止创建 → 降级为会话级互斥。
                if (GlobalMutexExists(globalName))
                {
                    ReleaseOwned(owned);
                    return new SingleInstanceGuard(baseName, false, null);
                }

                warning = "全局单实例互斥不可用，已降级为会话级互斥。";
            }
            catch (Exception exception)
            {
                warning = $"全局单实例互斥不可用，已降级为会话级互斥：{exception.Message}";
            }
        }

        return new SingleInstanceGuard(baseName, true, warning, owned);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        ReleaseOwned(_mutexes);
        _mutexes.Clear();
    }

    private static bool GlobalMutexExists(string name)
    {
        try
        {
            using Mutex existing = Mutex.OpenExisting(name);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
        catch (WaitHandleCannotBeOpenedException)
        {
            return false;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static void ReleaseOwned(List<Mutex> mutexes)
    {
        foreach (Mutex mutex in mutexes)
        {
            try
            {
                mutex.ReleaseMutex();
            }
            catch (Exception)
            {
                // 非持有线程或已释放：忽略，最终以 Dispose 关闭句柄。
            }
            finally
            {
                try
                {
                    mutex.Dispose();
                }
                catch (Exception)
                {
                }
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
