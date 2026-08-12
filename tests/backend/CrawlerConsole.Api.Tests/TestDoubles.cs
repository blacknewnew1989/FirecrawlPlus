using System.Net;
using CrawlerConsole.Api.Contracts;
using CrawlerConsole.Api.Firecrawl;
using CrawlerConsole.Api.Safety;

namespace CrawlerConsole.Api.Tests;

internal sealed class FakeDnsResolver(params IPAddress[] addresses) : IDnsResolver
{
    private readonly IPAddress[] _addresses = addresses.Length == 0
        ? [IPAddress.Parse("93.184.216.34")]
        : addresses;

    public Task<IPAddress[]> ResolveAsync(string host, CancellationToken cancellationToken)
    {
        return Task.FromResult(_addresses);
    }
}

internal sealed class FakeSystemDnsResolver(params IPAddress[] addresses) : ISystemDnsResolver
{
    private readonly IPAddress[] _addresses = addresses;

    public int CallCount { get; private set; }

    public Task<IPAddress[]> ResolveAsync(string host, CancellationToken cancellationToken)
    {
        CallCount++;
        return Task.FromResult(_addresses);
    }
}

internal sealed class NeverCompletingSystemDnsResolver : ISystemDnsResolver
{
    private readonly TaskCompletionSource<IPAddress[]> _completion =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public int CallCount { get; private set; }

    public Task<IPAddress[]> ResolveAsync(string host, CancellationToken cancellationToken)
    {
        CallCount++;
        return _completion.Task;
    }
}

internal sealed class StubHttpMessageHandler(
    Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        return handler(request, cancellationToken);
    }
}

internal sealed class FakeFirecrawlClient : IFirecrawlClient
{
    public bool Ready { get; set; } = true;

    public ScrapeInput? LastScrapeInput { get; private set; }

    public MapInput? LastMapInput { get; private set; }

    public CrawlStartInput? LastCrawlInput { get; private set; }

    public string? LastCrawlId { get; private set; }

    public ApiExceptionFactory? ScrapeException { get; set; }

    public int ScrapeCallCount { get; private set; }

    public PageDocument ScrapeResult { get; set; } = new(
        "# Example",
        null,
        ["https://example.com/about"],
        new PageMetadata("Example", null, "https://example.com/", 200, "en"));

    public MapResult MapResult { get; set; } = new(
        [new MapLink("https://example.com/", "Example", null)],
        1);

    public CrawlStartResult CrawlStartResult { get; set; } =
        new("job-123", "/api/crawls/job-123");

    public CrawlStatusResult CrawlStatusResult { get; set; } =
        new("job-123", "scraping", 3, 1, null, null, []);

    public Task<PageDocument> ScrapeAsync(ScrapeInput request, CancellationToken cancellationToken)
    {
        ScrapeCallCount++;
        LastScrapeInput = request;
        if (ScrapeException is not null)
        {
            throw ScrapeException.Create();
        }

        return Task.FromResult(ScrapeResult);
    }

    public Task<MapResult> MapAsync(MapInput request, CancellationToken cancellationToken)
    {
        LastMapInput = request;
        return Task.FromResult(MapResult);
    }

    public Task<CrawlStartResult> StartCrawlAsync(CrawlStartInput request, CancellationToken cancellationToken)
    {
        LastCrawlInput = request;
        return Task.FromResult(CrawlStartResult);
    }

    public Task<CrawlStatusResult> GetCrawlStatusAsync(string id, CancellationToken cancellationToken)
    {
        LastCrawlId = id;
        return Task.FromResult(CrawlStatusResult with { Id = id });
    }

    public Task<bool> IsReadyAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(Ready);
    }
}

internal sealed record ApiExceptionFactory(Func<Exception> Factory)
{
    public Exception Create() => Factory();
}
