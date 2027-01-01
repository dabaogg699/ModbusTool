// © 2026 工控菜鸡刘 · ModbusTool · MIT License
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ModbusTool.App.Services;

/// <summary>
/// 单实例激活通道：广播已注册窗口消息，已有实例收到后恢复并激活主窗口。
/// 消息名按产品区分，主站与从站互不干扰；广播不可用时第二实例仍会给出中文提示后退出。
/// </summary>
public static class SingleInstanceActivation
{
    private const int HwndBroadcast = 0xFFFF;
    private const int SwRestore = 9;

    public static string BuildMessageName(string productName) =>
        $"ModbusTool.{productName.Trim()}.Activate";

    /// <summary>通知已运行实例激活主窗口（尽力而为，不抛出）。</summary>
    public static void RequestActivate(string productName)
    {
        try
        {
            uint message = RegisterWindowMessage(BuildMessageName(productName));
            if (message != 0)
            {
                PostMessage(new IntPtr(HwndBroadcast), message, IntPtr.Zero, IntPtr.Zero);
            }
        }
        catch (Exception)
        {
            // 激活属于体验优化：失败不能阻止第二实例显示提示并退出。
        }
    }

    /// <summary>在主窗口创建后挂接激活消息处理。</summary>
    public static void EnableActivationHandling(Window window, string productName)
    {
        ArgumentNullException.ThrowIfNull(window);
        uint message = RegisterWindowMessage(BuildMessageName(productName));
        if (message == 0)
        {
            return;
        }

        if (new WindowInteropHelper(window).Handle != IntPtr.Zero)
        {
            Attach(window, message);
        }
        else
        {
            window.SourceInitialized += (_, _) => Attach(window, message);
        }
    }

    private static void Attach(Window window, uint message)
    {
        IntPtr handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        HwndSource? source = HwndSource.FromHwnd(handle);
        if (source is null)
        {
            return;
        }

        source.AddHook((IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
        {
            if (msg == unchecked((int)message))
            {
                BringToFront(window, hwnd);
                handled = true;
            }

            return IntPtr.Zero;
        });
    }

    private static void BringToFront(Window window, IntPtr handle)
    {
        try
        {
            if (window.WindowState == WindowState.Minimized)
            {
                window.WindowState = WindowState.Normal;
            }

            ShowWindow(handle, SwRestore);
            SetForegroundWindow(handle);
            window.Activate();
        }
        catch (Exception)
        {
            // 激活失败不影响已有实例继续运行。
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint RegisterWindowMessage(string message);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hWnd, int cmdShow);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}
