using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;

namespace HFUTCampusNet;

/// <summary>
/// 校园网 HTTP 通道的证书校验策略。
///
/// 背景：校园自助服务网关（172.18.3.3 / 121.251.19.62）是 IP 直连，证书主体不可能与 IP 匹配，
/// 只能放宽；而所有 *.hfut.edu.cn 与 api.github.com 的证书链均有效（实测 ssl_verify_result=0），
/// 没有理由继续无条件信任——那会让 DNS 劫持或中间人攻击可以静默读取学号、密码、Cookie 与成绩。
///
/// 因此策略是「按目标主机判定」：IP 字面量放行（校方自签/域名证书的必然结果），域名一律走系统默认校验。
/// 与 macOS 上游把 URLSessionDelegate 里的 useCredential 一律改为 performDefaultHandling 的取向一致，
/// 只是保留了对 IP 直连网关的兼容。
/// </summary>
public static class CampusHttp
{
    /// <summary>供 HttpClientHandler.ServerCertificateCustomValidationCallback 直接使用。</summary>
    public static bool ValidateCertificate(
        HttpRequestMessage? request,
        X509Certificate2? certificate,
        X509Chain? chain,
        SslPolicyErrors errors)
    {
        if (errors == SslPolicyErrors.None) return true;

        var host = request?.RequestUri?.Host;
        if (!string.IsNullOrEmpty(host) && IsIpLiteral(host))
        {
            // 只容忍「证书与主机名不匹配」这一类错误；证书本身无效（链断裂/过期/被吊销）仍然拒绝
            var onlyNameMismatch =
                (errors & SslPolicyErrors.RemoteCertificateNameMismatch) != 0 &&
                (errors & SslPolicyErrors.RemoteCertificateChainErrors) == 0 &&
                (errors & SslPolicyErrors.RemoteCertificateNotAvailable) == 0;
            if (onlyNameMismatch) return true;
        }

        return false;
    }

    private static bool IsIpLiteral(string host)
    {
        return IPAddress.TryParse(host.Trim('[', ']'), out _);
    }
}
