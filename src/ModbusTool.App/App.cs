// © 2026 工控菜鸡刘 · ModbusTool · MIT License
using System.IO;
using ModbusCore.Common;

namespace ModbusTool.App;

/// <summary>
/// 共享日志入口。独立主站/从站入口在启动前设置各自的文件名前缀，
/// 避免双进程同时写同一个日志文件导致后启动方持续失败。
/// </summary>
public static class App
{
    private static string _logPrefix = "ModbusTool";
    private static RollingFileLogService? _log;

    public static RollingFileLogService Log => _log ??= new RollingFileLogService(
        ModbusTool.App.Services.AppDataPathHelper.LogsFolder,
        _logPrefix);

    /// <summary>必须在首次访问 Log 之前调用，且只能调用一次。</summary>
    public static void SetLogPrefix(string filePrefix)
    {
        ArgumentGuard.ThrowIfNullOrWhiteSpace(filePrefix);
        if (_log is not null)
        {
            throw new InvalidOperationException("日志服务已初始化，无法再修改文件名前缀。");
        }

        _logPrefix = filePrefix;
    }
}
