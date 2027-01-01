// © 2026 工控菜鸡刘 · ModbusTool · MIT License
using ModbusCore.Common;

namespace ModbusCore.Tests;

public sealed class SingleInstanceGuardTests
{
    [Fact]
    public void SecondInstanceWithSameKeyIsRejectedAndDifferentProductAllowed()
    {
        string scope = "S-1-5-21-test-" + Guid.NewGuid().ToString("N");
        using SingleInstanceGuard first = SingleInstanceGuard.TryAcquire("ModbusMaster", scope, includeGlobalScope: false);
        Assert.True(first.IsFirstInstance);
        Assert.Null(first.Warning);
        Assert.Contains("ModbusMaster", first.InstanceName);

        using SingleInstanceGuard second = SingleInstanceGuard.TryAcquire("ModbusMaster", scope, includeGlobalScope: false);
        Assert.False(second.IsFirstInstance);

        // 主站与从站必须允许同时运行。
        using SingleInstanceGuard slave = SingleInstanceGuard.TryAcquire("ModbusSlave", scope, includeGlobalScope: false);
        Assert.True(slave.IsFirstInstance);
    }

    [Fact]
    public void DisposingFirstInstanceReleasesMutexForRelaunch()
    {
        string scope = "S-1-5-21-test-" + Guid.NewGuid().ToString("N");
        SingleInstanceGuard first = SingleInstanceGuard.TryAcquire("ModbusSlave", scope, includeGlobalScope: false);
        Assert.True(first.IsFirstInstance);
        first.Dispose();

        using SingleInstanceGuard relaunched = SingleInstanceGuard.TryAcquire("ModbusSlave", scope, includeGlobalScope: false);
        Assert.True(relaunched.IsFirstInstance);
    }

    [Fact]
    public void MutexNameIncludesSanitizedUserScope()
    {
        string scope = "S-1-5-21-1000/domain\\user";
        using SingleInstanceGuard guard = SingleInstanceGuard.TryAcquire("ModbusMaster", scope, includeGlobalScope: false);
        Assert.DoesNotContain("/", guard.InstanceName);
        Assert.DoesNotContain("\\", guard.InstanceName);
        Assert.Contains("S-1-5-21-1000_domain_user", guard.InstanceName);
    }
}
