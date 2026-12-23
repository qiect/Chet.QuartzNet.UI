using System.Net;
using System.Net.Sockets;

namespace Chet.QuartzNet.Core.Helpers;

/// <summary>
/// API 作业目标地址与请求方法校验。
/// 通过协议、主机名、DNS 解析结果与 IP 网段检查，阻止访问本机、内网与保留地址；
/// 可通过 allowPrivateNetwork 显式允许私有网络地址（仍禁止回环、链路本地/云元数据与保留地址）。
/// </summary>
public static class ApiUrlValidator
{
    private static readonly HashSet<string> AllowedMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        "GET",
        "POST",
        "PUT",
        "DELETE",
        "PATCH",
        "HEAD",
        "OPTIONS",
    };

    /// <summary>
    /// 判断 API 请求方法是否在允许列表内
    /// </summary>
    public static bool IsAllowedMethod(string? method)
    {
        return !string.IsNullOrWhiteSpace(method) && AllowedMethods.Contains(method.Trim());
    }

    /// <summary>
    /// 校验 API URL 的基本格式（不发起 DNS 查询）
    /// </summary>
    public static bool TryValidateSyntax(
        string? url,
        out Uri? uri,
        out string error,
        bool allowPrivateNetwork = false
    )
    {
        uri = null;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(url))
        {
            error = "API URL不能为空";
            return false;
        }

        var trimmed = url.Trim();
        if (
            !Uri.TryCreate(trimmed, UriKind.Absolute, out var parsed)
            || (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps)
        )
        {
            error = "API URL必须为有效的 http/https 地址";
            return false;
        }

        if (!string.IsNullOrEmpty(parsed.UserInfo))
        {
            error = "API URL不允许包含用户名或密码";
            return false;
        }

        var host = parsed.DnsSafeHost;
        if (string.IsNullOrWhiteSpace(host))
        {
            error = "API URL主机名不能为空";
            return false;
        }

        if (
            host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)
        )
        {
            error = "API URL不允许指向本机";
            return false;
        }

        if (
            !allowPrivateNetwork
            && (
                host.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
                || host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase)
            )
        )
        {
            error = "API URL不允许指向本地或内网主机";
            return false;
        }

        uri = parsed;
        return true;
    }

    /// <summary>
    /// 校验 API URL 并检查其 DNS 解析结果是否为可访问地址
    /// </summary>
    public static async Task<(bool Success, string Error)> ValidateAsync(
        string? url,
        CancellationToken cancellationToken = default,
        bool allowPrivateNetwork = false
    )
    {
        if (!TryValidateSyntax(url, out var uri, out var error, allowPrivateNetwork))
        {
            return (false, error);
        }

        try
        {
            var addresses = await ResolveAsync(uri!.Host, cancellationToken);
            if (addresses.Length == 0)
            {
                return (false, "无法解析API目标主机");
            }

            if (addresses.Any(address => IsBlockedAddress(address, allowPrivateNetwork)))
            {
                return (
                    false,
                    allowPrivateNetwork
                        ? "API URL不允许指向回环、链路本地或保留地址"
                        : "API URL不允许指向内网、回环、链路本地或保留地址"
                );
            }

            return (true, string.Empty);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is SocketException or ArgumentException)
        {
            return (false, $"无法解析API目标主机: {ex.Message}");
        }
    }

    /// <summary>
    /// 解析主机为 IP 地址列表
    /// </summary>
    public static async Task<IPAddress[]> ResolveAsync(
        string host,
        CancellationToken cancellationToken = default
    )
    {
        var normalized = host.Trim('[', ']');
        if (IPAddress.TryParse(normalized, out var literal))
        {
            return new[] { literal };
        }

        return await Dns.GetHostAddressesAsync(normalized, cancellationToken);
    }

    /// <summary>
    /// 判断 IP 地址是否属于禁止访问的地址。
    /// allowPrivateNetwork 为 true 时允许私有网段（RFC1918、CGNAT、IPv6 ULA），
    /// 但回环、链路本地（含云元数据地址）、组播与保留地址始终禁止。
    /// </summary>
    public static bool IsBlockedAddress(IPAddress address, bool allowPrivateNetwork = false)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            if (b[0] == 0 || b[0] == 127)
            {
                return true;
            }
            if (b[0] == 169 && b[1] == 254)
            {
                return true;
            }
            if (b[0] == 10)
            {
                return !allowPrivateNetwork;
            }
            if (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
            {
                return !allowPrivateNetwork;
            }
            if (b[0] == 192 && b[1] == 168)
            {
                return !allowPrivateNetwork;
            }
            if (b[0] == 100 && b[1] >= 64 && b[1] <= 127)
            {
                return !allowPrivateNetwork;
            }
            if (b[0] == 192 && b[1] == 0 && (b[2] == 0 || b[2] == 2))
            {
                return true;
            }
            if (b[0] == 198 && (b[1] == 18 || b[1] == 19))
            {
                return true;
            }
            if (b[0] == 198 && b[1] == 51 && b[2] == 100)
            {
                return true;
            }
            if (b[0] == 203 && b[1] == 0 && b[2] == 113)
            {
                return true;
            }
            if (b[0] >= 224)
            {
                return true;
            }
            return false;
        }

        if (
            IPAddress.IsLoopback(address)
            || address.IsIPv6LinkLocal
            || address.IsIPv6SiteLocal
            || address.IsIPv6Multicast
        )
        {
            return true;
        }

        var bytes = address.GetAddressBytes();
        if (bytes.Length != 16)
        {
            return true;
        }

        // IPv4-compatible 地址（::x.x.x.x）按内嵌 IPv4 判断
        var firstTwelveZero = true;
        for (var i = 0; i < 12; i++)
        {
            if (bytes[i] != 0)
            {
                firstTwelveZero = false;
                break;
            }
        }
        if (firstTwelveZero)
        {
            return IsBlockedAddress(new IPAddress(bytes[12..16]), allowPrivateNetwork);
        }

        // fc00::/7（唯一本地地址）
        if ((bytes[0] & 0xFE) == 0xFC)
        {
            return !allowPrivateNetwork;
        }

        // 2001:db8::/32（文档示例地址）
        if (bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x0D && bytes[3] == 0xB8)
        {
            return true;
        }

        return false;
    }
}
