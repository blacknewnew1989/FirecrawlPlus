using CrawlerConsole.Api.Contracts;
using CrawlerConsole.Api.Firecrawl;
using CrawlerConsole.Api.Safety;
using CrawlerConsole.Api.Validation;

namespace CrawlerConsole.Api.Endpoints;

public static class ScrapeEndpoints
{
    public static IEndpointRouteBuilder MapScrapeEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/scrape", ScrapeAsync)
            .WithName("scrapePage");

        return endpoints;
    }

    private static async Task<IResult> ScrapeAsync(
        ScrapeRequest? request,
        UrlSafetyValidator urlSafetyValidator,
        IFirecrawlClient firecrawlClient,
        CancellationToken cancellationToken)
    {
        var input = RequestValidator.Validate(request);
        var safeUri = await urlSafetyValidator.ValidateAsync(input.Url, cancellationToken);
        var result = await firecrawlClient.ScrapeAsync(
            input with { Url = safeUri.AbsoluteUri },
            cancellationToken);

        return Results.Ok(SuccessResponse<PageDocument>.From(result));
    }
}
