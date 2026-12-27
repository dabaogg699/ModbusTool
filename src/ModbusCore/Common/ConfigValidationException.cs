// © 2026 工控菜鸡刘 · ModbusTool · MIT License
namespace ModbusCore.Common;

/// <summary>
/// 配置语义校验失败（JSON 可解析但字段非法，例如端口越界、站号 0）。
/// 与物理损坏（JSON 解析/IO/权限异常）区分：原文件必须保留，不得按损坏备份或重置。
/// </summary>
public sealed class ConfigValidationException : Exception
{
    public ConfigValidationException(string message)
        : base(message)
    {
    }

    public ConfigValidationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
