// © 2026 工控菜鸡刘 · ModbusTool · MIT License
using System.IO;
using System.Security.Principal;
using System.Windows;
using System.Windows.Threading;
using ModbusCore.Common;
using ModbusTool.App.Services;

namespace ModbusTool.App;

/// <summary>
/// 双入口程序共用的启动与退出流程：单实例守卫、日志、全局异常兜底、命令行工作区参数解析。
/// </summary>
public static class AppHost
{
    private static bool _startupAborted;
    private static SingleInstanceGuard? _singleInstanceGuard;

    public static bool OnStartup(Application application, string productName, StartupEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(application);
        App.SetLogPrefix(productName);

        // 单实例守卫：按程序名 + 用户 SID 区分，主站与从站可同时运行。
        // 第二实例优先激活已有窗口并传递命令行工作区路径；送达即静默退出，失败才显示 4 秒自动关闭提示。
        _singleInstanceGuard = SingleInstanceGuard.TryAcquire(productName, GetUserScope());
        if (!_singleInstanceGuard.IsFirstInstance)
        {
            _startupAborted = true;
            string? workspacePath = ResolveWorkspacePath(e.Args);
            bool delivered = SingleInstanceActivation.TryActivateExisting(productName, workspacePath);
            if (!delivered)
            {
                SingleInstanceActivation.ShowActivationFailedNotice(productName, workspacePath is not null);
            }

            application.Shutdown(0);
            return false;
        }

        application.DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        // 用户数据目录（模板/工作区/运行缓存/日志）必须最先就绪；不可写时终止启动，避免后续写入持续失败。
        if (!Services.AppDataPathHelper.EnsureCreated())
        {
            _startupAborted = true;
            MessageBox.Show(
                $"用户数据目录（{Services.AppDataPathHelper.Root}）创建失败。\n\n"
                + "请检查当前用户对 APPDATA 目录的写入权限，或联系管理员。程序将退出。",
                "用户数据目录不可用",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            application.Shutdown(2);
            return false;
        }

        App.Log.Write(
            ToolLogLevel.Information,
            "系统",
            $"{productName} 启动，版本 {GetEntryVersion()}，参数：{string.Join(' ', e.Args)}");
        if (!string.IsNullOrWhiteSpace(_singleInstanceGuard.Warning))
        {
            App.Log.Write(ToolLogLevel.Warning, "系统", _singleInstanceGuard.Warning);
        }

        CleanupBackups();
        return true;
    }

    public static void OnExit(ExitEventArgs e)
    {
        TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;
        try
        {
            if (!_startupAborted)
            {
                App.Log.Write(ToolLogLevel.Information, "系统", $"程序退出，代码 {e.ApplicationExitCode}");
                App.Log.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        }
        finally
        {
            _singleInstanceGuard?.Dispose();
            _singleInstanceGuard = null;
        }
    }

    private static string GetUserScope()
    {
        try
        {
            using WindowsIdentity identity = WindowsIdentity.GetCurrent();
            string? sid = identity.User?.Value;
            if (!string.IsNullOrWhiteSpace(sid))
            {
                return sid;
            }
        }
        catch (Exception)
        {
            // 无法读取 SID 时退化为域/用户名，至少保证同一登录会话内的单实例保护。
        }

        return $"{Environment.UserDomainName}-{Environment.UserName}";
    }

    private static void CleanupBackups()
    {
        try
        {
            BackupCleanupResult result = BackupRetention.Cleanup(AppDataPathHelper.BackupsFolder);
            if (result.DeletedCount > 0 || result.FailedCount > 0)
            {
                string suffix = result.FailedCount > 0 ? $"，失败 {result.FailedCount} 个" : string.Empty;
                App.Log.Write(
                    result.FailedCount > 0 ? ToolLogLevel.Warning : ToolLogLevel.Information,
                    "系统",
                    $"损坏配置备份清理：删除 {result.DeletedCount} 个，保留 {result.RemainingCount} 个（{result.RemainingBytes} 字节）{suffix}");
            }
        }
        catch (Exception exception)
        {
            App.Log.Write(ToolLogLevel.Warning, "系统", $"清理损坏配置备份失败：{exception.Message}", exception);
        }
    }

    /// <summary>
    /// 解析命令行中已存在的工作区文件路径；独立主站入口据此在启动时自动打开工作区。
    /// </summary>
    public static string? ResolveWorkspacePath(IEnumerable<string> arguments)
    {
        return arguments.FirstOrDefault(argument =>
            !argument.StartsWith('-') && File.Exists(argument));
    }

    public static Version GetEntryVersion()
    {
        return System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(1, 0, 0);
    }

    /// <summary>主窗口创建后挂接单实例激活消息（由第二实例发送 WM_COPYDATA 触发恢复/置前与可选工作区打开）。</summary>
    public static void EnableActivationHandling(
        Window window,
        string productName,
        Action<string?>? onWorkspacePath = null)
    {
        SingleInstanceActivation.EnableActivationHandling(window, productName, onWorkspacePath);
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        WriteCriticalLog("UI 线程未处理异常", e.Exception);
    }

    private static void OnUnhandledException(object? sender, UnhandledExceptionEventArgs e)
    {
        WriteCriticalLog("应用程序域未处理异常", e.ExceptionObject as Exception);
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        WriteCriticalLog("后台任务未观察异常", e.Exception);
    }

    /// <summary>
    /// 崩溃兜底日志必须先同步等待落盘再返回，否则进程终止时后台日志队列来不及写出崩溃原因。
    /// 两段都吞掉自身异常，确保异常处理路径绝不二次抛出。
    /// </summary>
    private static void WriteCriticalLog(string message, Exception? exception)
    {
        try
        {
            App.Log.Write(ToolLogLevel.Error, "系统", message, exception);
        }
        catch (Exception)
        {
        }

        try
        {
            App.Log.TryFlush(TimeSpan.FromSeconds(2));
        }
        catch (Exception)
        {
        }
    }
}
