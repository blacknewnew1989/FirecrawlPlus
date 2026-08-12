namespace CrawlerConsole.Api.Contracts;

public sealed class ScrapeRequest
{
    public string? Url { get; init; }

    public IReadOnlyList<string>? Formats { get; init; } = ["markdown", "links"];

    public bool OnlyMainContent { get; init; } = true;

    public int TimeoutMs { get; init; } = 60_000;

    public long MaxAgeMs { get; init; } = 300_000;
}

public sealed class MapRequest
{
    public string? Url { get; init; }

    public string? Search { get; init; }

    public int Limit { get; init; } = 500;
}

public sealed class CrawlStartRequest
{
    public string? Url { get; init; }

    public int Limit { get; init; } = 50;

    public int MaxDiscoveryDepth { get; init; } = 2;

    public int MaxConcurrency { get; init; } = 2;

    public IReadOnlyList<string>? IncludePaths { get; init; } = [];

    public IReadOnlyList<string>? ExcludePaths { get; init; } = [];

    public bool OnlyMainContent { get; init; } = true;
}
