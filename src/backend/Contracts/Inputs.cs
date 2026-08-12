namespace CrawlerConsole.Api.Contracts;

public sealed record ScrapeInput(
    string Url,
    IReadOnlyList<string> Formats,
    bool OnlyMainContent,
    int TimeoutMs,
    long MaxAgeMs);

public sealed record MapInput(string Url, string? Search, int Limit);

public sealed record CrawlStartInput(
    string Url,
    int Limit,
    int MaxDiscoveryDepth,
    int MaxConcurrency,
    IReadOnlyList<string> IncludePaths,
    IReadOnlyList<string> ExcludePaths,
    bool OnlyMainContent);
