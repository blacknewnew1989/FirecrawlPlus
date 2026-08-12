using System.Text.Json.Serialization;

namespace CrawlerConsole.Api.Firecrawl;

internal enum FirecrawlOperation
{
    Scrape,
    Map,
    StartCrawl,
    GetCrawlStatus,
}

internal sealed record FirecrawlScrapeRequest(
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("formats")] IReadOnlyList<string> Formats,
    [property: JsonPropertyName("onlyMainContent")] bool OnlyMainContent,
    [property: JsonPropertyName("timeout")] int Timeout,
    [property: JsonPropertyName("maxAge")] long MaxAge);

internal sealed record FirecrawlMapRequest(
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("search")] string? Search,
    [property: JsonPropertyName("limit")] int Limit);

internal sealed record FirecrawlCrawlRequest(
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("limit")] int Limit,
    [property: JsonPropertyName("maxDiscoveryDepth")] int MaxDiscoveryDepth,
    [property: JsonPropertyName("maxConcurrency")] int MaxConcurrency,
    [property: JsonPropertyName("includePaths")] IReadOnlyList<string> IncludePaths,
    [property: JsonPropertyName("excludePaths")] IReadOnlyList<string> ExcludePaths,
    [property: JsonPropertyName("scrapeOptions")] FirecrawlCrawlScrapeOptions ScrapeOptions);

internal sealed record FirecrawlCrawlScrapeOptions(
    [property: JsonPropertyName("formats")] IReadOnlyList<string> Formats,
    [property: JsonPropertyName("onlyMainContent")] bool OnlyMainContent);
