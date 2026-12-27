// © 2026 工控菜鸡刘 · ModbusTool · MIT License
using System.Windows;
using ModbusTool.App.Services;
using ModbusTool.Update;

namespace ModbusTool.App.Views;

/// <summary>
/// 【检查更新】弹窗（G14 第一步）：手动触发检查、可切换“启动时自动检查”（默认关），
/// 有新版只提醒并启用“打开下载页面”，不静默下载或替换程序文件。
/// </summary>
public partial class UpdateWindow : Window
{
    private readonly UpdateCoordinator _coordinator = new();
    private UpdateSettings _settings = new();
    private bool _loading;

    public UpdateWindow()
    {
        InitializeComponent();
        CurrentVersionText.Text = $"v{UpdateCoordinator.CurrentVersion}";
        Loaded += OnLoaded;
        Closed += (_, _) => _coordinator.Dispose();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        _loading = true;
        try
        {
            _settings = await _coordinator.LoadSettingsAsync();
            AutoCheckBox.IsChecked = _settings.AutoCheck;
        }
        finally
        {
            _loading = false;
        }
    }

    private async void OnAutoCheckChanged(object sender, RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        _settings.AutoCheck = AutoCheckBox.IsChecked == true;
        try
        {
            await _coordinator.SaveSettingsAsync(_settings);
        }
        catch (Exception exception)
        {
            ResultText.Text = $"保存更新设置失败：{exception.Message}";
        }
    }

    private async void OnCheckClick(object sender, RoutedEventArgs e)
    {
        CheckButton.IsEnabled = false;
        OpenReleaseButton.IsEnabled = false;
        ResultText.Text = "正在检查更新…";
        try
        {
            UpdateCheckResult result = await _coordinator.CheckAsync(_settings);
            if (result.UpdateAvailable)
            {
                string notes = string.IsNullOrWhiteSpace(result.Manifest.Notes)
                    ? string.Empty
                    : $"\n\n更新说明：\n{result.Manifest.Notes}";
                ResultText.Text = $"发现新版本 v{result.LatestVersion}（当前 v{result.CurrentVersion}）。{notes}"
                    + "\n\n是否打开 GitHub Releases 下载页面？";
                OpenReleaseButton.IsEnabled = true;
            }
            else
            {
                ResultText.Text = $"当前已是最新版本（v{result.CurrentVersion}）。";
            }
        }
        catch (Exception exception)
        {
            string message = exception.Message;
            if (!message.Contains("可能原因", StringComparison.Ordinal))
            {
                message = $"{message}。{UpdateFailureGuidance.Describe(exception)}";
            }

            ResultText.Text = $"检查更新失败：{message}";
        }
        finally
        {
            CheckButton.IsEnabled = true;
        }
    }

    private void OnOpenReleaseClick(object sender, RoutedEventArgs e) => UpdateCoordinator.OpenReleasePage();
}
