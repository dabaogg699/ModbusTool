// © 2026 工控菜鸡刘 · ModbusTool · MIT License
using System.Net.Sockets;
using ModbusCore.ModbusProtocol;
using ModbusTool.App.Services;

namespace ModbusMaster.Tests;

public sealed class G14GuidanceTests
{
    [Fact]
    public void EveryModbusExceptionCodeHasCauseAndSuggestion()
    {
        foreach (ModbusExceptionCode code in Enum.GetValues<ModbusExceptionCode>())
        {
            string text = ModbusErrorGuidance.ForExceptionCode(code);
            Assert.Contains($"0x{(byte)code:X2}", text);
            Assert.Contains("可能原因", text);
            Assert.Contains("建议", text);
        }

        Assert.Contains("寄存器", ModbusErrorGuidance.ForExceptionCode(ModbusExceptionCode.IllegalDataAddress));
    }

    [Fact]
    public void CommonLinkFailuresHaveActionableGuidance()
    {
        string timeout = ModbusErrorGuidance.ForException(new TimeoutException());
        Assert.Contains("站号", timeout);
        Assert.Contains("响应超时", timeout);
        Assert.Contains("可能原因", timeout);
        Assert.Contains("建议", timeout);

        string crc = ModbusErrorGuidance.ForException(new ModbusProtocolException("The RTU CRC is invalid."));
        Assert.Contains("CRC", crc);
        Assert.Contains("终端电阻", crc);
        Assert.Contains("波特率", crc);

        string refused = ModbusErrorGuidance.ForException(new SocketException((int)SocketError.ConnectionRefused));
        Assert.Contains("连接被拒绝", refused);
        Assert.Contains("监听", refused);

        string closed = ModbusErrorGuidance.ForException(new IOException("disposed"));
        Assert.Contains("链路被关闭", closed);

        string denied = ModbusErrorGuidance.ForException(new UnauthorizedAccessException());
        Assert.Contains("串口", denied);

        Assert.Equal(string.Empty, ModbusErrorGuidance.ForException(null));
        Assert.Contains("可能原因", ModbusErrorGuidance.ForException(new InvalidOperationException("未知")));
    }
}
