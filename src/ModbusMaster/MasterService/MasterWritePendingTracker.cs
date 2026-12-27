// © 2026 工控菜鸡刘 · ModbusTool · MIT License
using System.Collections.Concurrent;

namespace ModbusMaster;

/// <summary>
/// 按会话实例隔离的写入锁定表。锁定从写命令入队开始，到对应从站应答或失败为止；
/// 轮询刷新应先查询此表，避免旧值覆盖用户刚输入的预览值。
/// </summary>
public sealed class MasterWritePendingTracker
{
    private readonly ConcurrentDictionary<(byte UnitId, ushort Address), byte> _pending = new();

    public int Count => _pending.Count;

    public bool TryBegin(byte unitId, ushort address) => _pending.TryAdd((unitId, address), 0);

    /// <summary>
    /// 原子锁定连续地址区间（多寄存器写入使用）。任一段已被锁定则回滚本次已获取的锁并返回 false。
    /// </summary>
    public bool TryBeginRange(byte unitId, ushort startAddress, int count)
    {
        if (count < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(count));
        }

        for (int index = 0; index < count; index++)
        {
            ushort address = (ushort)(startAddress + index);
            if (_pending.TryAdd((unitId, address), 0))
            {
                continue;
            }

            for (int rollback = 0; rollback < index; rollback++)
            {
                _pending.TryRemove((unitId, (ushort)(startAddress + rollback)), out _);
            }

            return false;
        }

        return true;
    }

    public bool IsPending(byte unitId, ushort address) => _pending.ContainsKey((unitId, address));

    public bool Complete(byte unitId, ushort address) => _pending.TryRemove((unitId, address), out _);

    /// <summary>解除连续地址区间的写入锁；至少解除一个时为 true。</summary>
    public bool CompleteRange(byte unitId, ushort startAddress, int count)
    {
        bool completed = false;
        for (int index = 0; index < count; index++)
        {
            completed |= _pending.TryRemove((unitId, (ushort)(startAddress + index)), out _);
        }

        return completed;
    }

    public void Clear() => _pending.Clear();
}
