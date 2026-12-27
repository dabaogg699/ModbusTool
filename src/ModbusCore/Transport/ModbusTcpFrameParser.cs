// © 2026 工控菜鸡刘 · ModbusTool · MIT License
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using ModbusCore.ModbusProtocol;

namespace ModbusCore.Transport;

public sealed class ModbusTcpFrameParser
{
    private readonly List<byte> _buffer = [];

    public int BufferedByteCount => _buffer.Count;

    public void Append(ReadOnlySpan<byte> data)
    {
        if (!data.IsEmpty)
        {
            _buffer.AddRange(data.ToArray());
        }
    }

    public bool TryReadFrame(out ModbusTcpFrame? frame)
    {
        frame = null;
        try
        {
            if (!ModbusTcpFrame.TryParse(
                    CollectionsMarshal.AsSpan(_buffer),
                    out frame,
                    out int bytesConsumed))
            {
                return false;
            }

            _buffer.RemoveRange(0, bytesConsumed);
            return true;
        }
        catch
        {
            // 只丢弃当前坏帧之前的字节，保留同一批数据里的后续有效帧，避免异常现场整段丢帧。
            Resynchronize();
            frame = null;
            throw;
        }
    }

    /// <summary>
    /// 在缓冲区中寻找下一个可信的 MBAP 头（协议标识为 0 且长度合法），丢弃其之前的残帧；
    /// 找不到可信头时清空缓冲区，等待下一批数据。
    /// </summary>
    private void Resynchronize()
    {
        ReadOnlySpan<byte> buffer = CollectionsMarshal.AsSpan(_buffer);
        for (int offset = 1; offset + 6 <= buffer.Length; offset++)
        {
            if (buffer[offset + 2] != 0 || buffer[offset + 3] != 0)
            {
                continue;
            }

            int length = BinaryPrimitives.ReadUInt16BigEndian(buffer[(offset + 4)..]);
            if (length is >= 2 and <= 254)
            {
                _buffer.RemoveRange(0, offset);
                return;
            }
        }

        _buffer.Clear();
    }

    public void Reset()
    {
        _buffer.Clear();
    }
}
