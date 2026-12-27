// © 2026 工控菜鸡刘 · ModbusTool · MIT License
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using ModbusCore.Common;
using ModbusTool.Update;

namespace ModbusTool.App.Services;

/// <summary>
/// 更新检查协调（G14 第一步）：手动检查 + 可选启动检查（默认关闭）。
/// 检查到新版本只提醒并打开 GitHub Releases 页面，不自动下载/替换；
/// 设置保存在 %APPDATA%\ModbusTool\runtime-cache\update-settings.json。
/// </summary>
public sealed class UpdateCoordinator : IDisposable
{
    public const string SettingsFileName = "update-settings.json";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true
    };

    private readonly UpdateService _service = new();

    public string SettingsFilePath => Path.Combine(AppDataPathHelper.RuntimeCacheFolder, SettingsFileName);

    public static Version CurrentVersion
    {
        get
        {
            Version? version = Assembly.GetEntryAssembly()?.GetName().Version;
            return version is null
                ? new Version(1, 0, 0)
                : new Version(version.Major, version.Minor, Math.Max(version.Build, 0));
        }
    }

    /// <summary>
    /// 读取设置；文件缺失时返回默认值，文件损坏时备份到 backups、写 Warning 日志并回退默认值，
    /// 随后原子写回有效设置（启动自动检查关闭），避免每次启动重复失败。
    /// </summary>
    public async Task<UpdateSettings> LoadSettingsAsync()
    {
        SafeLoadResult<UpdateSettings> result = await SafeConfigLoader.LoadOrDefaultAsync(
            SettingsFilePath,
            (path, cancellationToken) => new ValueTask<UpdateSettings>(
                UpdateSettings.LoadAsync(path, cancellationToken)),
            () => new UpdateSettings(),
            onRecovered: (path, exception, backup) =>
            {
                string backupText = backup is null ? "备份失败" : $"已备份为 {backup}";
                App.Log.Write(ToolLogLevel.Warning, "更新",
                    $"更新设置加载失败（{path}），{backupText}，已恢复默认设置：{exception.Message}", exception);
            },
            backupDirectory: AppDataPathHelper.BackupsFolder).ConfigureAwait(true);
        if (result.Recovered)
        {
            try
            {
                await SaveSettingsAsync(result.Value).ConfigureAwait(true);
            }
            catch (Exception exception)
            {
                App.Log.Write(ToolLogLevel.Warning, "更新", $"恢复默认更新设置写回失败：{exception.Message}", exception);
            }
        }

        return result.Value;
    }

    public async Task SaveSettingsAsync(UpdateSettings settings)
    {
        settings.Validate();
        await AtomicFile.WriteAllTextAsync(SettingsFilePath, JsonSerializer.Serialize(settings, SerializerOptions)).ConfigureAwait(true);
    }

    public Task<UpdateCheckResult> CheckAsync(UpdateSettings settings, CancellationToken cancellationToken = default)
    {
        string manifestUrl = string.IsNullOrWhiteSpace(settings.ManifestUrl)
            ? UpdateSettings.DefaultManifestUrl
            : settings.ManifestUrl;
        return _service.CheckAsync(manifestUrl, CurrentVersion, cancellationToken);
    }

    /// <summary>打开 GitHub Releases 最新版下载页面（由用户手动选择对应包）。</summary>
    public static void OpenReleasePage()
    {
        try
        {
            Process.Start(new ProcessStartInfo(UpdateSettings.ReleasePageUrl) { UseShellExecute = true });
        }
        catch (Exception exception)
        {
            App.Log.Write(ToolLogLevel.Warning, "更新", $"无法打开浏览器：{exception.Message}", exception);
        }
    }

    public void Dispose() => _service.Dispose();

    /// <summary>
    /// 启动时可选检查：仅当用户在“检查更新”里启用自动检查（默认关闭）时执行。
    /// 发现新版本弹窗询问是否打开下载页面；网络等原因失败只写日志，不打断启动。
    /// </summary>
    public static async Task RunStartupCheckAsync(Window owner)
    {
        try
        {
            using UpdateCoordinator coordinator = new();
            UpdateSettings settings = await coordinator.LoadSettingsAsync();
            if (!settings.AutoCheck)
            {
                return;
            }

            UpdateCheckResult result = await coordinator.CheckAsync(settings);
            if (!result.UpdateAvailable)
            {
                return;
            }

            string notes = string.IsNullOrWhiteSpace(result.Manifest.Notes)
                ? string.Empty
                : $"\n\n更新说明：\n{result.Manifest.Notes}";
            MessageBoxResult answer = MessageBox.Show(
                owner,
                $"发现新版本 v{result.LatestVersion}（当前 v{result.CurrentVersion}）。{notes}\n\n是否打开 GitHub Releases 下载页面？",
                "发现新版本",
                MessageBoxButton.YesNo,
                MessageBoxImage.Information);
            if (answer == MessageBoxResult.Yes)
            {
                OpenReleasePage();
            }
        }
        catch (Exception exception)
        {
            App.Log.Write(ToolLogLevel.Warning, "更新", $"启动时检查更新失败：{exception.Message}", exception);
        }
    }
}
