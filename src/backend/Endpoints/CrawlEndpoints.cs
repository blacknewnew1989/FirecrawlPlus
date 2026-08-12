using CrawlerConsole.Api.Configuration;
using CrawlerConsole.Api.Contracts;
using CrawlerConsole.Api.Firecrawl;
using CrawlerConsole.Api.Safety;
using CrawlerConsole.Api.Validation;

namespace CrawlerConsole.Api.Endpoints;

public static class CrawlEndpoints
{
    public static IEndpointRouteBuilder MapCrawlEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/crawls", StartCrawlAsync)
            .WithName("startCrawl");

        endpoints.MapGet("/api/crawls/{id}", GetCrawlStatusAsync)
            .WithName("getCrawlStatus");

        return endpoints;
    }

    private static async Task<IResult> StartCrawlAsync(
        CrawlStartRequest? request,
        BackendOptions backendOptions,
        UrlSafetyValidator urlSafetyValidator,
        IFirecrawlClient firecrawlClient,
        CancellationToken cancellationToken)
    {
        var input = RequestValidator.Validate(request, backendOptions);
        var safeUri = await urlSafetyValidator.ValidateAsync(input.Url, cancellationToken);
        var result = await firecrawlClient.StartCrawlAsync(
            input with { Url = safeUri.AbsoluteUri },
            cancellationToken);

        return Results.Ok(SuccessResponse<CrawlStartResult>.From(result));
    }

    private static async Task<IResult> GetCrawlStatusAsync(
        string? id,
        IFirecrawlClient firecrawlClient,
        CancellationToken cancellationToken)
    {
        var validatedId = RequestValidator.ValidateCrawlId(id);
        var result = await firecrawlClient.GetCrawlStatusAsync(validatedId, cancellationToken);
        return Results.Ok(SuccessResponse<CrawlStatusResult>.From(result));
    }
}
