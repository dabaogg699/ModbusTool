// © 2026 工控菜鸡刘 · ModbusTool · MIT License
// G13 验收压测（无界面）：直接驱动 ModbusMaster.Core / ModbusSlave.Core 真实 TCP 环回。
// 用法：dotnet run -c Release --project StressHarness.csproj -- <highfreq|soak> <minutes> <output.txt>
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using ModbusCore.ModbusDataModel;
using ModbusCore.ModbusProtocol;
using ModbusCore.Transport;
using ModbusMaster;
using ModbusSlave;

internal static class Program
{
    private static StreamWriter _log = null!;

    private static async Task<int> Main(string[] args)
    {
        string mode = args.Length > 0 ? args[0] : "highfreq";
        double minutes = args.Length > 1 ? double.Parse(args[1], CultureInfo.InvariantCulture) : 10;
        string output = args.Length > 2 ? args[2] : $"stress-{mode}.txt";

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
        await using (_log = new StreamWriter(output, append: false, new UTF8Encoding(false)) { AutoFlush = true })
        {
            Log($"G13 无界面压测 mode={mode} minutes={minutes}");
            Log($"开始时间(UTC)={DateTimeOffset.UtcNow:O} 运行时={Environment.Version} 进程={Environment.ProcessId}");
            try
            {
                bool ok = mode == "soak"
                    ? await RunSoakAsync(minutes)
                    : await RunHighFrequencyAsync(minutes);
                Log($"结论：{(ok ? "PASS" : "FAIL")}");
                return ok ? 0 : 1;
            }
            catch (Exception exception)
            {
                Log("异常：" + exception);
                Log("结论：FAIL");
                return 1;
            }
        }
    }

    private static async Task<bool> RunHighFrequencyAsync(double minutes)
    {
        SlaveStationManager stations = new([1]);
        await using SlaveService slave = new(stations);
        using CancellationTokenSource cts = new();
        await slave.StartTcpAsync(IPAddress.Loopback, 0, cts.Token);

        TcpTransport transport = new();
        await using MasterService master = new(
            transport,
            new TcpMasterFrameCodec(),
            token => transport.ConnectAsync(IPAddress.Loopback.ToString(), slave.TcpEndPoint!.Port, token),
            new MasterServiceOptions
            {
                ResponseTimeout = TimeSpan.FromSeconds(1),
                RetryCount = 0,
                RetryDelay = TimeSpan.Zero,
                ReconnectDelay = TimeSpan.Zero,
                FrameInterval = TimeSpan.Zero,
                QueueCapacity = 1000
            });

        Guid deviceId = Guid.NewGuid();
        master.ConfigurePolling(
        [
            new PollSchedule
            {
                DeviceId = deviceId,
                BlockId = Guid.NewGuid(),
                UnitId = 1,
                Request = ModbusRequest.CreateRead(ModbusFunction.ReadHoldingRegisters, 0, 10),
                Interval = TimeSpan.FromMilliseconds(100),
                ResponseTimeout = TimeSpan.FromSeconds(1),
                RetryCount = 0
            },
            new PollSchedule
            {
                DeviceId = deviceId,
                BlockId = Guid.NewGuid(),
                UnitId = 1,
                Request = ModbusRequest.CreateRead(ModbusFunction.ReadHoldingRegisters, 10, 10),
                Interval = TimeSpan.FromMilliseconds(100),
                ResponseTimeout = TimeSpan.FromSeconds(1),
                RetryCount = 0
            }
        ]);
        Log("配置：TCP 127.0.0.1 环回，站号 1，FC03 读取 0–9 与 10–19，轮询周期 100 ms，超时 1 s，重试 0");

        MasterWritePendingTracker pending = new();
        const int registerCount = 20;
        ushort[] displayed = new ushort[registerCount];
        ushort[] confirmed = new ushort[registerCount];
        int stalePollsSkipped = 0;
        int pollResponses = 0;

        // 与 MasterViewModel.UpdateRegisterRows 相同：pending 中的地址丢弃轮询回填，保持“写入中”预览。
        master.ResponseReceived += (_, e) =>
        {
            if (!e.IsPoll || e.Response.IsException)
            {
                return;
            }

            ushort[] values = e.Response.GetRegisters();
            Interlocked.Increment(ref pollResponses);
            for (int index = 0; index < values.Length; index++)
            {
                int address = e.Request.Address + index;
                if (address >= registerCount)
                {
                    continue;
                }

                if (pending.IsPending(e.UnitId, (ushort)address))
                {
                    if (displayed[address] != values[index])
                    {
                        Interlocked.Increment(ref stalePollsSkipped);
                    }

                    continue;
                }

                displayed[address] = values[index];
                confirmed[address] = values[index];
            }
        };

        await master.StartAsync(cts.Token);
        Stopwatch stopwatch = Stopwatch.StartNew();
        TimeSpan duration = TimeSpan.FromMinutes(minutes);
        Process process = Process.GetCurrentProcess();
        long startPrivate = process.PrivateMemorySize64;
        long startWorking = process.WorkingSet64;
        long startHandles = process.HandleCount;
        Log($"基线：私有内存 {startPrivate / 1024d / 1024d:F1} MB，工作集 {startWorking / 1024d / 1024d:F1} MB，句柄 {startHandles}");

        int writes = 0;
        int writeFailures = 0;
        int multiWrites = 0;
        ushort nextValue = 3000;
        DateTime nextSample = DateTime.UtcNow.AddMinutes(1);
        while (stopwatch.Elapsed < duration)
        {
            bool multi = writes % 6 == 5;
            Stopwatch writeWatch = Stopwatch.StartNew();
            if (multi)
            {
                int address = writes * 2 % 18;
                if (address >= 10)
                {
                    address = 10 + (address - 10) / 2 * 2;
                }

                address = Math.Min(address, registerCount - 2);
                ushort v0 = ++nextValue;
                ushort v1 = ++nextValue;
                if (pending.TryBeginRange(1, (ushort)address, 2))
                {
                    displayed[address] = v0;
                    displayed[address + 1] = v1;
                    try
                    {
                        ModbusResponse response = await master.ExecuteAsync(
                            1, ModbusRequest.CreateWriteMultipleRegisters((ushort)address, [v0, v1]), cancellationToken: cts.Token);
                        pending.CompleteRange(1, (ushort)address, 2);
                        if (response.IsException)
                        {
                            writeFailures++;
                            restored(displayed, confirmed, address, 2);
                        }
                        else
                        {
                            confirmed[address] = v0;
                            confirmed[address + 1] = v1;
                            multiWrites++;
                        }
                    }
                    catch
                    {
                        pending.CompleteRange(1, (ushort)address, 2);
                        writeFailures++;
                        restored(displayed, confirmed, address, 2);
                    }
                }
            }
            else
            {
                int address = writes % registerCount;
                ushort v = ++nextValue;
                if (pending.TryBegin(1, (ushort)address))
                {
                    displayed[address] = v;
                    try
                    {
                        ModbusResponse response = await master.ExecuteAsync(
                            1, ModbusRequest.CreateWriteSingleRegister((ushort)address, v), cancellationToken: cts.Token);
                        pending.Complete(1, (ushort)address);
                        if (response.IsException)
                        {
                            writeFailures++;
                            displayed[address] = confirmed[address];
                        }
                        else
                        {
                            confirmed[address] = v;
                        }
                    }
                    catch
                    {
                        pending.Complete(1, (ushort)address);
                        writeFailures++;
                        displayed[address] = confirmed[address];
                    }
                }
            }

            writes++;
            if (DateTime.UtcNow >= nextSample)
            {
                LogSample(master, process, writes, multiWrites, writeFailures, pollResponses, stalePollsSkipped, startPrivate);
                nextSample = nextSample.AddMinutes(1);
            }

            int wait = Math.Max(0, 250 - (int)writeWatch.ElapsedMilliseconds);
            if (wait > 0)
            {
                await Task.Delay(wait, cts.Token);
            }
        }

        await Task.Delay(600, cts.Token); // 让最后一批轮询应答落地
        ushort[] slaveValues = stations.GetOrAddStation(1).ReadHoldingRegisters(0, registerCount);
        bool registersMatch = slaveValues.AsSpan().SequenceEqual(confirmed);
        MasterStatisticsSnapshot stats = master.GetStatistics();
        Log($"结束时间(UTC)={DateTimeOffset.UtcNow:O} 运行 {stopwatch.Elapsed.TotalMinutes:F1} 分钟");
        Log($"写入：总数 {writes}（其中 FC16 多寄存器 {multiWrites}），失败 {writeFailures}；轮询应答 {pollResponses} 条，pending 期间跳过的过期回填 {stalePollsSkipped} 次");
        Log($"统计：成功 {stats.SuccessfulExchanges}，错误 {stats.Errors}，超时 {stats.Timeouts}，重试 {stats.Retries}，重连 {stats.Reconnects}，丢弃轮询 {stats.DroppedPollCommands}，队列 {master.QueuedCommandCount}，平均响应 {stats.AverageResponseMilliseconds:F3} ms");
        Log($"从站寄存器与主站最后写入一致：{registersMatch}");
        if (!registersMatch)
        {
            Log("主站期望：" + string.Join(',', confirmed));
            Log("从站实际：" + string.Join(',', slaveValues));
        }

        long endPrivate = process.PrivateMemorySize64;
        long endWorking = process.WorkingSet64;
        long endHandles = process.HandleCount;
        Log($"结束：私有内存 {endPrivate / 1024d / 1024d:F1} MB（Δ{(endPrivate - startPrivate) / 1024d / 1024d:+0.0;-0.0}），工作集 {endWorking / 1024d / 1024d:F1} MB（Δ{(endWorking - startWorking) / 1024d / 1024d:+0.0;-0.0}），句柄 {endHandles}（Δ{endHandles - startHandles:+0;-0}）");

        await master.StopAsync();
        bool pass = writeFailures == 0
            && stats.Errors == 0
            && stats.Timeouts == 0
            && stats.Retries == 0
            && registersMatch
            && writes > 0;
        return pass;

        static void restored(ushort[] displayed, ushort[] confirmed, int address, int count)
        {
            for (int index = 0; index < count; index++)
            {
                displayed[address + index] = confirmed[address + index];
            }
        }
    }

    private static async Task<bool> RunSoakAsync(double minutes)
    {
        SlaveStationManager stations = new([1, 9]);
        await using SlaveService slave = new(stations);
        using CancellationTokenSource cts = new();
        await slave.StartTcpAsync(IPAddress.Loopback, 0, cts.Token);

        TcpTransport transport = new();
        await using MasterService master = new(
            transport,
            new TcpMasterFrameCodec(),
            token => transport.ConnectAsync(IPAddress.Loopback.ToString(), slave.TcpEndPoint!.Port, token),
            new MasterServiceOptions
            {
                ResponseTimeout = TimeSpan.FromSeconds(1),
                RetryCount = 0,
                RetryDelay = TimeSpan.Zero,
                ReconnectDelay = TimeSpan.FromSeconds(1),
                FrameInterval = TimeSpan.Zero,
                QueueCapacity = 1000
            });
        master.ConfigurePolling(
        [
            new PollSchedule
            {
                DeviceId = Guid.NewGuid(),
                BlockId = Guid.NewGuid(),
                UnitId = 1,
                Request = ModbusRequest.CreateRead(ModbusFunction.ReadHoldingRegisters, 0, 10),
                Interval = TimeSpan.FromMilliseconds(100),
                ResponseTimeout = TimeSpan.FromSeconds(1),
                RetryCount = 0
            }
        ]);
        await master.StartAsync(cts.Token);
        Log("浸泡配置：站号 1 持续 100 ms 轮询 0–9；站号 9 每 30 秒删除并按同站号重建（验证 _allStores 生命周期与数据区释放）");

        Stopwatch stopwatch = Stopwatch.StartNew();
        TimeSpan duration = TimeSpan.FromMinutes(minutes);
        Process process = Process.GetCurrentProcess();
        long baselinePrivate = 0;
        long baselineWorking = 0;
        DateTime nextSample = DateTime.UtcNow.AddMinutes(1);
        DateTime nextChurn = DateTime.UtcNow.AddSeconds(30);
        DateTime nextRead = DateTime.UtcNow.AddSeconds(5);
        int churns = 0;
        int churnFailures = 0;
        int readFailures = 0;

        while (stopwatch.Elapsed < duration)
        {
            if (DateTime.UtcNow >= nextChurn)
            {
                nextChurn = nextChurn.AddSeconds(30);
                try
                {
                    ModbusDataStore old = stations.GetOrAddStation(9);
                    bool removed = stations.RemoveStation(9);
                    bool disposed = false;
                    try
                    {
                        _ = old.ReadHoldingRegisters(0, 1);
                    }
                    catch (ObjectDisposedException)
                    {
                        disposed = true;
                    }

                    ModbusDataStore fresh = stations.GetOrAddStation(9);
                    fresh.WriteHoldingRegisters(0, [0x1234]);
                    ModbusResponse read = await master.ExecuteAsync(
                        9, ModbusRequest.CreateRead(ModbusFunction.ReadHoldingRegisters, 0, 1), cancellationToken: cts.Token);
                    bool ok = removed && disposed && !ReferenceEquals(old, fresh)
                        && !read.IsException && read.GetRegisters()[0] == 0x1234;
                    if (ok)
                    {
                        churns++;
                    }
                    else
                    {
                        churnFailures++;
                    }
                }
                catch
                {
                    churnFailures++;
                }
            }

            if (DateTime.UtcNow >= nextSample)
            {
                MasterStatisticsSnapshot stats = master.GetStatistics();
                long privateBytes = process.PrivateMemorySize64;
                long workingBytes = process.WorkingSet64;
                if (baselinePrivate == 0 && stopwatch.Elapsed >= TimeSpan.FromMinutes(Math.Min(5, minutes / 3)))
                {
                    baselinePrivate = privateBytes;
                    baselineWorking = workingBytes;
                }

                Log($"t={stopwatch.Elapsed.TotalMinutes:F1}min 私有 {privateBytes / 1048576d:F1} MB 工作集 {workingBytes / 1048576d:F1} MB 句柄 {process.HandleCount} GC堆 {GC.GetTotalMemory(false) / 1048576d:F1} MB | 成功 {stats.SuccessfulExchanges} 错误 {stats.Errors} 超时 {stats.Timeouts} 重连 {stats.Reconnects} | 站点重建 {churns}/{churnFailures} | 站点 {stations.UnitIds.Count}");
                nextSample = nextSample.AddMinutes(1);
            }

            if (DateTime.UtcNow >= nextRead)
            {
                nextRead = nextRead.AddSeconds(5);
                try
                {
                    ModbusResponse response = await master.ExecuteAsync(
                        1, ModbusRequest.CreateRead(ModbusFunction.ReadHoldingRegisters, 0, 1), cancellationToken: cts.Token);
                    if (response.IsException)
                    {
                        readFailures++;
                    }
                }
                catch
                {
                    readFailures++;
                }
            }

            await Task.Delay(500, cts.Token);
        }

        MasterStatisticsSnapshot final = master.GetStatistics();
        long finalPrivate = process.PrivateMemorySize64;
        long finalWorking = process.WorkingSet64;
        Log($"结束：运行 {stopwatch.Elapsed.TotalMinutes:F1} 分钟，成功 {final.SuccessfulExchanges}，错误 {final.Errors}，超时 {final.Timeouts}，重连 {final.Reconnects}");
        Log($"浸泡内存：基准(预热后) 私有 {baselinePrivate / 1048576d:F1} MB / 工作集 {baselineWorking / 1048576d:F1} MB；结束 私有 {finalPrivate / 1048576d:F1} MB / 工作集 {finalWorking / 1048576d:F1} MB");
        Log($"站点重建 {churns} 次，失败 {churnFailures}；手动读失败 {readFailures}；站点数 {stations.UnitIds.Count}");
        await master.StopAsync();
        return churnFailures == 0 && readFailures == 0 && final.Errors == 0 && final.Timeouts == 0 && churns > 0;
    }

    private static void LogSample(
        MasterService master,
        Process process,
        int writes,
        int multiWrites,
        int writeFailures,
        int pollResponses,
        int stalePollsSkipped,
        long startPrivate)
    {
        MasterStatisticsSnapshot stats = master.GetStatistics();
        double privateMb = process.PrivateMemorySize64 / 1048576d;
        Log($"t={DateTime.Now:HH:mm:ss} 私有 {privateMb:F1} MB(Δ{(process.PrivateMemorySize64 - startPrivate) / 1048576d:+0.0;-0.0}) 工作集 {process.WorkingSet64 / 1048576d:F1} MB 句柄 {process.HandleCount} | 写入 {writes}(FC16 {multiWrites}) 失败 {writeFailures} | 轮询应答 {pollResponses} 跳过过期回填 {stalePollsSkipped} | 成功 {stats.SuccessfulExchanges} 错误 {stats.Errors} 超时 {stats.Timeouts} 重试 {stats.Retries} 重连 {stats.Reconnects} 丢弃轮询 {stats.DroppedPollCommands} 队列 {master.QueuedCommandCount}");
    }

    private static void Log(string message) => _log.WriteLine($"[{DateTime.Now:HH:mm:ss}] {message}");
}
