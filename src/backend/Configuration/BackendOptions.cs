namespace CrawlerConsole.Api.Configuration;

public sealed record BackendOptions
{
    public const int ContractMaxUrlLength = 2048;
    public const int ContractMaxCrawlPages = 500;
    public const int ContractMaxCrawlDepth = 5;
    public const int ContractMaxCrawlConcurrency = 5;
    public const long DefaultMaxRequestBodyBytes = 64 * 1024;

    public required int MaxCrawlPages { get; init; }

    public required int MaxCrawlDepth { get; init; }

    public required int MaxCrawlConcurrency { get; init; }

    public int MaxUrlLength => ContractMaxUrlLength;

    public long MaxRequestBodyBytes => DefaultMaxRequestBodyBytes;

    public static BackendOptions FromConfiguration(IConfiguration configuration)
    {
        if (ReadBoolean(configuration, "ALLOW_PRIVATE_NETWORK", false))
        {
            throw new InvalidOperationException(
                "ALLOW_PRIVATE_NETWORK must remain false in this MVP because private targets are not supported.");
        }

        return new BackendOptions
        {
            MaxCrawlPages = ReadInteger(
                configuration,
                "MAX_CRAWL_PAGES",
                ContractMaxCrawlPages,
                1,
                ContractMaxCrawlPages),
            MaxCrawlDepth = ReadInteger(
                configuration,
                "MAX_CRAWL_DEPTH",
                ContractMaxCrawlDepth,
                0,
                ContractMaxCrawlDepth),
            MaxCrawlConcurrency = ReadInteger(
                configuration,
                "MAX_CRAWL_CONCURRENCY",
                ContractMaxCrawlConcurrency,
                1,
                ContractMaxCrawlConcurrency),
        };
    }

    private static int ReadInteger(
        IConfiguration configuration,
        string key,
        int defaultValue,
        int minimum,
        int maximum)
    {
        var raw = configuration[key];
        if (string.IsNullOrWhiteSpace(raw))
        {
            return defaultValue;
        }

        if (!int.TryParse(raw, out var parsed) || parsed < minimum || parsed > maximum)
        {
            throw new InvalidOperationException(
                $"Configuration value {key} must be an integer from {minimum} to {maximum}.");
        }

        return parsed;
    }

    private static bool ReadBoolean(IConfiguration configuration, string key, bool defaultValue)
    {
        var raw = configuration[key];
        if (string.IsNullOrWhiteSpace(raw))
        {
            return defaultValue;
        }

        if (!bool.TryParse(raw, out var parsed))
        {
            throw new InvalidOperationException($"Configuration value {key} must be true or false.");
        }

        return parsed;
    }
}
