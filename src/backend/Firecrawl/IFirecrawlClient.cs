using CrawlerConsole.Api.Contracts;

namespace CrawlerConsole.Api.Firecrawl;

public interface IFirecrawlClient
{
    Task<PageDocument> ScrapeAsync(ScrapeInput request, CancellationToken cancellationToken);

    Task<MapResult> MapAsync(MapInput request, CancellationToken cancellationToken);

    Task<CrawlStartResult> StartCrawlAsync(CrawlStartInput request, CancellationToken cancellationToken);

    Task<CrawlStatusResult> GetCrawlStatusAsync(string id, CancellationToken cancellationToken);

    Task<bool> IsReadyAsync(CancellationToken cancellationToken);
}
