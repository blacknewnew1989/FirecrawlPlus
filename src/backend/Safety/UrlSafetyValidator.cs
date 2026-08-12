using System.Net;
using System.Net.Sockets;
using CrawlerConsole.Api.Configuration;
using CrawlerConsole.Api.Errors;

namespace CrawlerConsole.Api.Safety;

public sealed class UrlSafetyValidator(IDnsResolver dnsResolver, BackendOptions options)
{
    private static readonly HashSet<int> AllowedPorts = [80, 443];

    public async Task<Uri> ValidateAsync(string? rawUrl, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            throw InvalidUrl("URL 不能为空。");
        }

        if (rawUrl.Length > options.MaxUrlLength)
        {
            throw InvalidUrl($"URL 长度不能超过 {options.MaxUrlLength} 个字符。");
        }

        if (!string.Equals(rawUrl, rawUrl.Trim(), StringComparison.Ordinal))
        {
            throw InvalidUrl("URL 首尾不能包含空白字符。");
        }

        if (!Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            string.IsNullOrWhiteSpace(uri.Host))
        {
            throw InvalidUrl("URL 必须是有效的 http 或 https 地址。");
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            throw NotAllowed("URL 中不能包含用户名或密码。");
        }

        if (!AllowedPorts.Contains(uri.Port))
        {
            throw NotAllowed("当前只允许访问 80 或 443 端口。");
        }

        var host = uri.IdnHost.Trim('[', ']').TrimEnd('.');
        if (IsLocalHostName(host))
        {
            throw NotAllowed("该地址指向本机或本地域名。");
        }

        if (IPAddress.TryParse(host, out var literalAddress))
        {
            EnsureAllowedAddress(literalAddress);
            return uri;
        }

        IPAddress[] addresses;
        try
        {
            addresses = await dnsResolver.ResolveAsync(host, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (DnsResolutionTimeoutException exception)
        {
            throw new ApiException(
                StatusCodes.Status403Forbidden,
                ApiErrorCodes.UrlNotAllowed,
                "无法在安全时限内确认该域名解析到公网地址，已拒绝抓取。",
                null,
                exception);
        }
        catch (Exception exception) when (exception is SocketException or ArgumentException)
        {
            throw new ApiException(
                StatusCodes.Status403Forbidden,
                ApiErrorCodes.UrlNotAllowed,
                "无法确认该域名解析到公网地址，已拒绝抓取。",
                null,
                exception);
        }

        if (addresses.Length == 0)
        {
            throw NotAllowed("该域名没有可验证的公网地址。");
        }

        foreach (var address in addresses)
        {
            EnsureAllowedAddress(address);
        }

        return uri;
    }

    private void EnsureAllowedAddress(IPAddress address)
    {
        if (IpAddressRules.IsDisallowed(address))
        {
            throw NotAllowed("该地址指向本机、私有网络或保留网络，当前配置不允许抓取。");
        }
    }

    private static bool IsLocalHostName(string host)
    {
        return host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
               host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase) ||
               host.Equals("local", StringComparison.OrdinalIgnoreCase) ||
               host.EndsWith(".local", StringComparison.OrdinalIgnoreCase);
    }

    private static ApiException InvalidUrl(string message)
    {
        return new ApiException(StatusCodes.Status400BadRequest, ApiErrorCodes.InvalidUrl, message);
    }

    private static ApiException NotAllowed(string message)
    {
        return new ApiException(StatusCodes.Status403Forbidden, ApiErrorCodes.UrlNotAllowed, message);
    }
}
