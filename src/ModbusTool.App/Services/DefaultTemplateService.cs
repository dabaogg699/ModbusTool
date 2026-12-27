// © 2026 工控菜鸡刘 · ModbusTool · MIT License
using System.IO;
using System.Reflection;
using ModbusMaster;

namespace ModbusTool.App.Services;

/// <summary>
/// 内置出厂默认模板（只读，随 exe 嵌入分发）与 last.mbwork 的加载 / 保存。
/// 启动优先恢复上次工作区；不存在或损坏时回退到内置默认模板。
/// </summary>
public static class DefaultTemplateService
{
    private const string ResourceName = "ModbusTool.App.Assets.Templates.default-template.mbwork";

    /// <summary>从嵌入资源读取内置默认模板（每次返回独立副本）。</summary>
    public static async ValueTask<MasterWorkspace> LoadBuiltInAsync(CancellationToken cancellationToken = default)
    {
        Assembly assembly = typeof(DefaultTemplateService).Assembly;
        using Stream stream = assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("内置默认模板资源缺失：" + ResourceName);
        MasterWorkspace workspace = await ModbusMaster.MasterWorkspaceManager
            .DeserializeWorkspaceAsync(stream, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException("内置默认模板解析失败。");
        return workspace;
    }

    /// <summary>
    /// last.mbwork 损坏时由启动流程调用：移动到 backups 目录并返回备份路径（失败返回 null），
    /// 避免损坏现场被退出时的 last.mbwork 覆盖丢失。
    /// </summary>
    public static string? BackupCorruptLastWorkspace() =>
        ModbusCore.Common.SafeConfigLoader.TryBackupCorruptFile(
            AppDataPathHelper.LastWorkspaceFile,
            AppDataPathHelper.BackupsFolder);

    /// <summary>退出时把当前工作区另存为 last.mbwork；失败不影响退出。</summary>
    public static async ValueTask SaveLastAsync(MasterWorkspaceManager manager)
    {
        try
        {
            Directory.CreateDirectory(AppDataPathHelper.WorkspacesFolder);
            await manager.WriteSnapshotAsync(AppDataPathHelper.LastWorkspaceFile).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // 退出保存失败静默忽略，避免影响正常关闭。
        }
    }
}
