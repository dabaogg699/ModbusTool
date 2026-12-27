using ModbusCore.Common;

namespace ModbusCore.Tests;

public sealed class LastWorkspaceSaveGateTests
{
    [Fact]
    public void StartsAllowed()
    {
        LastWorkspaceSaveGate gate = new();

        Assert.True(gate.ShouldSave());
        Assert.False(gate.ShouldSkipSave);
    }

    [Fact]
    public void ValidationFailureBlocksSaveUntilExplicitSaveSucceeds()
    {
        LastWorkspaceSaveGate gate = new();

        gate.OnValidationFailed();
        Assert.False(gate.ShouldSave());
        Assert.True(gate.ShouldSkipSave);

        gate.OnSavedSuccessfully();
        Assert.True(gate.ShouldSave());
        Assert.False(gate.ShouldSkipSave);
    }

    [Fact]
    public void LoadingValidWorkspaceRestoresAutoSave()
    {
        LastWorkspaceSaveGate gate = new();
        gate.OnValidationFailed();

        gate.OnWorkspaceLoadedSuccessfully();

        Assert.True(gate.ShouldSave());
        Assert.False(gate.ShouldSkipSave);
    }
}
