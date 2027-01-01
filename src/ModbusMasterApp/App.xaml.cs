// © 2026 工控菜鸡刘 · ModbusTool · MIT License
using System.Windows;
using ModbusTool.App;

namespace ModbusMasterApp;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        if (!AppHost.OnStartup(this, "ModbusMaster", e))
        {
            base.OnStartup(e);
            return;
        }
        base.OnStartup(e);
        MasterWindow window = new(AppHost.ResolveWorkspacePath(e.Args));
        MainWindow = window;
        AppHost.EnableActivationHandling(window, "ModbusMaster", window.OpenWorkspaceFromExternal);
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        AppHost.OnExit(e);
        base.OnExit(e);
    }
}
