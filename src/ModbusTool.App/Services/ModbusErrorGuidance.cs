// © 2026 工控菜鸡刘 · ModbusTool · MIT License
using System.IO;
using System.Net.Sockets;
using ModbusCore.ModbusProtocol;

namespace ModbusTool.App.Services;

/// <summary>
/// 错误码引导表（G14 P0-4）：把主站通信异常转换为“可能原因 + 建议动作”，
/// 供状态栏、健康面板与日志统一引用。不依赖 WPF，可单元测试。
/// </summary>
public static class ModbusErrorGuidance
{
    public const string Empty = "";

    /// <summary>按异常类型与消息给出排查建议；无法归类的异常返回通用建议。</summary>
    public static string ForException(Exception? exception)
    {
        switch (exception)
        {
            case null:
                return Empty;
            case TimeoutException:
                return "可能原因：站号不匹配、从站未上电或未接线、网络/串口链路中断，或响应超时设置过短；"
                    + "建议：核对站号与接线，确认从站已监听且通信参数一致，必要时增大响应超时或重试次数。";
            case ModbusProtocolException protocol when protocol.Message.Contains("CRC", StringComparison.OrdinalIgnoreCase):
                return "CRC 校验失败。可能原因：波特率/校验位/停止位不匹配、RS485 A/B 线接反、缺少终端电阻或线路干扰；"
                    + "建议：核对串口参数，检查终端电阻、屏蔽接地与接线。";
            case ModbusProtocolException:
                return "报文格式异常。可能原因：串口参数不匹配或线路干扰导致帧错位；"
                    + "建议：核对波特率/校验位/停止位，检查接线与现场干扰。";
            case SocketException socket when socket.SocketErrorCode is SocketError.ConnectionRefused:
                return "连接被拒绝。可能原因：从站未启动监听、IP/端口不一致或被防火墙拦截；"
                    + "建议：确认从站监听地址与端口（默认 127.0.0.1:502）并放行防火墙。";
            case SocketException:
                return "网络连接异常。可能原因：网线/交换机故障、IP 不可达或网络被断开；"
                    + "建议：检查网络连通性与从站地址，确认从站在线后重试。";
            case IOException:
                return "链路被关闭。可能原因：连接被对端断开、串口被拔出或设备掉电；"
                    + "建议：检查串口/网线与从站供电，等待自动重连或重新启动轮询。";
            case UnauthorizedAccessException:
                return "串口被占用或拒绝访问。可能原因：其他程序（含另一主站会话）已打开该 COM 口；"
                    + "建议：关闭占用程序后重试，或更换串口。";
            case OperationCanceledException:
                return "请求已取消。可能原因：停止轮询、超时或切换会话；建议：确认会话状态后重试。";
            default:
                return $"可能原因：通信异常或配置不一致；建议：核对站号、功能码、地址与链路后重试（{exception.Message}）。";
        }
    }

    /// <summary>按 Modbus 异常码（0x01–0x0B）给出可能原因与建议动作。</summary>
    public static string ForExceptionCode(ModbusExceptionCode code) => code switch
    {
        ModbusExceptionCode.IllegalFunction =>
            "异常 0x01（非法功能码）。可能原因：从站不支持该功能码；建议：核对设备寄存器表，保持寄存器用 03/06/16、输入寄存器用 04、线圈用 01/05/15。",
        ModbusExceptionCode.IllegalDataAddress =>
            "异常 0x02（非法数据地址）。可能原因：寄存器/线圈地址超出从站范围或未映射；建议：核对起始地址、数量与从站寄存器表。",
        ModbusExceptionCode.IllegalDataValue =>
            "异常 0x03（非法数据值）。可能原因：写入值或数量超出允许范围；建议：核对写入值、寄存器数量（读保持寄存器 ≤125、写 ≤123）与数据类型。",
        ModbusExceptionCode.SlaveDeviceFailure =>
            "异常 0x04（从站设备故障）。可能原因：从站内部错误或开启了故障注入“强制异常”；建议：检查从站状态与故障注入设置后重试。",
        ModbusExceptionCode.Acknowledge =>
            "异常 0x05（已确认）。可能原因：从站正在执行耗时操作；建议：稍后重试。",
        ModbusExceptionCode.SlaveDeviceBusy =>
            "异常 0x06（从站忙）。可能原因：从站处理能力不足或被其他主站占用；建议：降低轮询频率或稍后重试。",
        ModbusExceptionCode.NegativeAcknowledge =>
            "异常 0x07（否定确认）。可能原因：从站拒绝执行该写请求；建议：核对从站写权限与寄存器属性。",
        ModbusExceptionCode.MemoryParityError =>
            "异常 0x08（存储奇偶校验错误）。可能原因：从站存储区数据异常；建议：检查从站设备状态。",
        ModbusExceptionCode.GatewayPathUnavailable =>
            "异常 0x0A（网关路径不可用）。可能原因：网关配置错误或网关未就绪；建议：检查网关配置与网络路径。",
        ModbusExceptionCode.GatewayTargetDeviceFailedToRespond =>
            "异常 0x0B（网关目标设备无响应）。可能原因：网关下游从站离线或地址不匹配；建议：检查目标从站的站号与接线。",
        _ => $"异常 0x{(byte)code:X2}。建议：核对该异常码说明并检查从站配置与链路。"
    };
}
