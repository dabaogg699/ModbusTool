// © 2026 工控菜鸡刘 · ModbusTool · MIT License
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

namespace ModbusTool.App.Services;

/// <summary>
/// 单实例激活与工作区路径传递通道：使用 WM_COPYDATA 向同产品已运行实例发送激活请求
/// （可携带 UTF-16 工作区路径），通过返回值确认送达；消息名按产品区分，主站与从站互不干扰。
/// </summary>
public static class SingleInstanceActivation
{
    private const int WmCopyData = 0x004A;
    private const uint SmtoAbortIfHung = 0x0002;
    private const int SwRestore = 9;

    public static string BuildMessageName(string productName) =>
        $"ModbusTool.{productName.Trim()}.Activate";

    /// <summary>
    /// 尝试激活已运行实例并传递可选工作区路径；成功返回 true（第二实例应直接退出，不再弹窗）。
    /// 跨完整性级别可能被 UIPI 拦截，此时返回 false 并由调用方显示自动关闭提示。
    /// </summary>
    public static bool TryActivateExisting(string productName, string? workspacePath)
    {
        uint magic = RegisterWindowMessage(BuildMessageName(productName));
        if (magic == 0)
        {
            return false;
        }

        byte[]? payload = string.IsNullOrWhiteSpace(workspacePath)
            ? null
            : Encoding.Unicode.GetBytes(workspacePath + "\0");
        IntPtr dataPointer = IntPtr.Zero;
        try
        {
            if (payload is not null)
            {
                dataPointer = Marshal.AllocHGlobal(payload.Length);
                Marshal.Copy(payload, 0, dataPointer, payload.Length);
            }

            CopyDataStruct data = new()
            {
                dwData = new UIntPtr(magic),
                cbData = payload?.Length ?? 0,
                lpData = dataPointer
            };
            bool delivered = false;
            EnumWindows((hwnd, _) =>
            {
                if (delivered)
                {
                    return false;
                }

                if (!IsWindowVisible(hwnd))
                {
                    return true;
                }

                IntPtr sent = SendMessageTimeout(
                    hwnd,
                    WmCopyData,
                    IntPtr.Zero,
                    ref data,
                    SmtoAbortIfHung,
                    800,
                    out IntPtr result);
                if (sent != IntPtr.Zero && result != IntPtr.Zero)
                {
                    delivered = true;
                    return false;
                }

                return true;
            }, IntPtr.Zero);
            return delivered;
        }
        catch (Exception)
        {
            return false;
        }
        finally
        {
            if (dataPointer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(dataPointer);
            }
        }
    }

    /// <summary>在主窗口创建后挂接 WM_COPYDATA 激活消息处理，可选回调接收工作区路径。</summary>
    public static void EnableActivationHandling(
        Window window,
        string productName,
        Action<string?>? onWorkspacePath = null)
    {
        ArgumentNullException.ThrowIfNull(window);
        uint magic = RegisterWindowMessage(BuildMessageName(productName));
        if (magic == 0)
        {
            return;
        }

        void Attach()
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
                if (msg != WmCopyData || lParam == IntPtr.Zero)
                {
                    return IntPtr.Zero;
                }

                CopyDataStruct data = Marshal.PtrToStructure<CopyDataStruct>(lParam);
                if (data.dwData != new UIntPtr(magic))
                {
                    return IntPtr.Zero;
                }

                string? path = null;
                try
                {
                    if (data.cbData > 0 && data.lpData != IntPtr.Zero)
                    {
                        byte[] buffer = new byte[data.cbData];
                        Marshal.Copy(data.lpData, buffer, 0, buffer.Length);
                        path = Encoding.Unicode.GetString(buffer).TrimEnd('\0');
                    }
                }
                catch (Exception)
                {
                    path = null;
                }

                BringToFront(window, hwnd);
                try
                {
                    onWorkspacePath?.Invoke(string.IsNullOrWhiteSpace(path) ? null : path);
                }
                catch (Exception)
                {
                    // 已运行实例处理失败不能影响其继续运行。
                }

                handled = true;
                return new IntPtr(1);
            });
        }

        if (new WindowInteropHelper(window).Handle != IntPtr.Zero)
        {
            Attach();
        }
        else
        {
            window.SourceInitialized += (_, _) => Attach();
        }
    }

    /// <summary>
    /// 激活失败（如跨完整性级别被 UIPI 拦截）时的提示窗口：非阻塞风险，最多显示 4 秒自动关闭，
    /// 保证第二实例不会长期驻留。
    /// </summary>
    public static void ShowActivationFailedNotice(string productName, bool hadWorkspacePath)
    {
        string text = $"{productName} 已在运行，但未能自动切换窗口（可能权限级别不同）。\n\n请在任务栏切换到已打开的窗口。";
        if (hadWorkspacePath)
        {
            text += "\n本次要打开的工作区文件未发送成功，请在现有窗口中使用【打开】手动选择该文件；原文件未被修改。";
        }

        Window notice = new()
        {
            Title = "程序已在运行",
            Width = 460,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            Topmost = true,
            Content = new TextBlock
            {
                Text = text,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(20),
                FontSize = 13
            }
        };
        DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(4) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            notice.Close();
        };
        notice.Loaded += (_, _) => timer.Start();
        notice.ShowDialog();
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

    [StructLayout(LayoutKind.Sequential)]
    private struct CopyDataStruct
    {
        public UIntPtr dwData;
        public int cbData;
        public IntPtr lpData;
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint RegisterWindowMessage(string message);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr hWnd,
        uint msg,
        IntPtr wParam,
        ref CopyDataStruct lParam,
        uint flags,
        uint timeout,
        out IntPtr result);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hWnd, int cmdShow);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}
