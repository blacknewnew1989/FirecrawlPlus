namespace CrawlerConsole.Api.Safety;

public sealed record DnsResolverOptions
{
    public const long MaxResponseBytes = 64 * 1024;

    public required Uri BaseUri { get; init; }

    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(5);

    public static DnsResolverOptions FromConfiguration(IConfiguration configuration)
    {
        var raw = configuration["DNS_OVER_HTTPS_BASE_URL"] ?? "https://dns.google/";
        if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            string.IsNullOrWhiteSpace(uri.Host) ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment))
        {
            throw new InvalidOperationException(
                "DNS_OVER_HTTPS_BASE_URL must be an absolute https URL without credentials, query or fragment.");
        }

        return new DnsResolverOptions
        {
            BaseUri = new Uri(uri.AbsoluteUri.TrimEnd('/') + "/", UriKind.Absolute),
        };
    }
}
