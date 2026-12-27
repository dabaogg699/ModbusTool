// © 2026 工控菜鸡刘 · ModbusTool · MIT License
namespace ModbusTool.App.ViewModels;

/// <summary>
/// 主站通信错误状态（F6）：记录最近一次通信错误是否仍处于活动状态；
/// 断连/超时后首次收到正常应答时返回“通信已恢复”提示并复位，避免状态栏长期停留在旧错误文本。
/// </summary>
public sealed class MasterConnectionStatus
{
    public bool ErrorActive { get; private set; }

    public void MarkError() => ErrorActive = true;

    /// <summary>错误活动期间收到正常应答时返回恢复提示文本并复位；无错误或尚未恢复时返回 null。</summary>
    public string? BuildRecoveryMessage(bool isPoll, byte unitId, TimeSpan responseTime)
    {
        if (!ErrorActive)
        {
            return null;
        }

        ErrorActive = false;
        return $"{(isPoll ? "轮询" : "手动")}通信已恢复（站号 {unitId}，{responseTime.TotalMilliseconds:F1} ms）";
    }

    public void Reset() => ErrorActive = false;
}
