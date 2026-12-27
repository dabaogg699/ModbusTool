// © 2026 工控菜鸡刘 · ModbusTool · MIT License
using System.Net.Sockets;
using System.Security.Authentication;

namespace ModbusTool.Update;

/// <summary>
/// 更新检查/下载失败时的可读提示：每条都包含“可能原因 + 建议动作”，
/// 供更新服务异常消息与界面弹窗共用（G14：失败路径均有可读提示）。
/// </summary>
public static class UpdateFailureGuidance
{
    public const string Timeout =
        "可能原因：网络缓慢或更新服务器无响应；建议：稍后重试，或前往 GitHub Releases 页面手动下载。";

    public const string NetworkUnreachable =
        "可能原因：断网、DNS 解析失败、代理/防火墙拦截或 GitHub 暂时不可达；建议：检查网络后重试，或前往 GitHub Releases 页面手动下载。";

    public const string CertificateInvalid =
        "可能原因：系统时间不正确、公司代理替换了 HTTPS 证书或网络被劫持；建议：校准系统时间并检查代理设置，确认网络安全后再重试。";

    public const string ChecksumMismatch =
        "可能原因：下载内容损坏或文件被替换；建议：重试下载，并核对发布页 SHA256SUMS.txt。";

    public static string ForHttpStatus(int statusCode) => statusCode switch
    {
        404 => "可能原因：更新清单地址有误，或该版本尚未上传清单资产；建议：核对清单地址，或前往 GitHub Releases 页面手动下载。",
        401 or 403 => "可能原因：访问受限流或权限限制；建议：稍后重试，或前往 GitHub Releases 页面手动下载。",
        >= 500 => "可能原因：更新服务器暂时故障；建议：稍后重试，或前往 GitHub Releases 页面手动下载。",
        _ => "可能原因：更新服务器返回异常状态；建议：稍后重试，或前往 GitHub Releases 页面手动下载。"
    };

    /// <summary>按异常链（含 InnerException）识别断网、证书错误、超时并返回对应提示。</summary>
    public static string Describe(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            switch (current)
            {
                case AuthenticationException:
                    return CertificateInvalid;
                case SocketException:
                    return NetworkUnreachable;
                case TimeoutException:
                    return Timeout;
                case TaskCanceledException or OperationCanceledException:
                    return Timeout;
            }
        }

        return $"可能原因：{exception.Message}；建议：稍后重试，或前往 GitHub Releases 页面手动下载。";
    }
}
