// © 2026 工控菜鸡刘 · ModbusTool · MIT License
using ModbusCore.ModbusDataModel;
using ModbusCore.ModbusProtocol;

namespace ModbusTool.App.ViewModels;

/// <summary>主站远程写入请求影响的从站数据区与地址区间（F4：用于把表格行状态标为“远程写入”）。</summary>
public readonly record struct RemoteWriteRange(ModbusDataArea Area, int StartAddress, int Count)
{
    public bool Contains(int address) => address >= StartAddress && address < StartAddress + Count;

    /// <summary>仅写线圈/写寄存器功能码返回 true；读功能码与不支持的请求返回 false。</summary>
    public static bool TryCreate(ModbusRequest? request, out RemoteWriteRange range)
    {
        range = default;
        if (request is null)
        {
            return false;
        }

        (ModbusDataArea area, int count) = request.Function switch
        {
            ModbusFunction.WriteSingleCoil or ModbusFunction.WriteMultipleCoils
                => (ModbusDataArea.Coils, (int)request.Quantity),
            ModbusFunction.WriteSingleRegister or ModbusFunction.WriteMultipleRegisters
                => (ModbusDataArea.HoldingRegisters, (int)request.Quantity),
            _ => (default, 0)
        };
        if (count <= 0)
        {
            return false;
        }

        range = new RemoteWriteRange(area, request.Address, count);
        return true;
    }
}
