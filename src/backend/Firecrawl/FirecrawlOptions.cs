namespace CrawlerConsole.Api.Firecrawl;

public sealed record FirecrawlOptions
{
    public required Uri BaseUri { get; init; }

    public required TimeSpan RequestTimeout { get; init; }

    public static FirecrawlOptions FromConfiguration(IConfiguration configuration)
    {
        var rawBaseUrl = configuration["FIRECRAWL_BASE_URL"] ?? "http://firecrawl-api:3002";
        if (!Uri.TryCreate(rawBaseUrl, UriKind.Absolute, out var parsedBaseUri) ||
            (parsedBaseUri.Scheme != Uri.UriSchemeHttp && parsedBaseUri.Scheme != Uri.UriSchemeHttps) ||
            string.IsNullOrWhiteSpace(parsedBaseUri.Host) ||
            !string.IsNullOrEmpty(parsedBaseUri.UserInfo))
        {
            throw new InvalidOperationException(
                "FIRECRAWL_BASE_URL must be an absolute http or https URL without credentials.");
        }

        var baseUri = new Uri(parsedBaseUri.AbsoluteUri.TrimEnd('/') + "/", UriKind.Absolute);
        var timeoutSeconds = ReadTimeoutSeconds(configuration["FIRECRAWL_REQUEST_TIMEOUT_SECONDS"]);

        return new FirecrawlOptions
        {
            BaseUri = baseUri,
            RequestTimeout = TimeSpan.FromSeconds(timeoutSeconds),
        };
    }

    private static int ReadTimeoutSeconds(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return 75;
        }

        if (!int.TryParse(raw, out var timeoutSeconds) || timeoutSeconds is < 1 or > 300)
        {
            throw new InvalidOperationException(
                "FIRECRAWL_REQUEST_TIMEOUT_SECONDS must be an integer from 1 to 300.");
        }

        return timeoutSeconds;
    }
}
