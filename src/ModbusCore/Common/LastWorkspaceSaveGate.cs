// © 2026 工控菜鸡刘 · ModbusTool · MIT License
namespace ModbusCore.Common;

/// <summary>
/// 控制退出时是否自动保存 last.mbwork：上次工作区语义非法时先阻止覆盖，
/// 直到用户显式保存成功或重新加载/重置为有效工作区后恢复自动保存。
/// </summary>
public sealed class LastWorkspaceSaveGate
{
    public bool ShouldSkipSave { get; private set; }

    public bool ShouldSave() => !ShouldSkipSave;

    public void OnValidationFailed() => ShouldSkipSave = true;

    public void OnSavedSuccessfully() => ShouldSkipSave = false;

    public void OnWorkspaceLoadedSuccessfully() => ShouldSkipSave = false;
}
