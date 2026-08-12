namespace CrawlerConsole.Api.Contracts;

public sealed record SuccessResponse<T>(bool Success, T Data)
{
    public static SuccessResponse<T> From(T data) => new(true, data);
}

public sealed record LiveData(string Status);

public sealed record HealthData(
    string Api,
    string Firecrawl,
    string FirecrawlVersion,
    DateTimeOffset CheckedAt);

public sealed record PageDocument(
    string? Markdown,
    string? Html,
    IReadOnlyList<string> Links,
    PageMetadata Metadata);

public sealed record PageMetadata(
    string? Title,
    string? Description,
    string SourceUrl,
    int? StatusCode,
    string? Language);

public sealed record MapResult(IReadOnlyList<MapLink> Links, int Count);

public sealed record MapLink(string Url, string? Title, string? Description);

public sealed record CrawlStartResult(string Id, string StatusUrl);

public sealed record CrawlStatusResult(
    string Id,
    string Status,
    int Total,
    int Completed,
    string? Next,
    string? Error,
    IReadOnlyList<PageDocument> Pages);
