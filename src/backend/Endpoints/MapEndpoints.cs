using CrawlerConsole.Api.Contracts;
using CrawlerConsole.Api.Firecrawl;
using CrawlerConsole.Api.Safety;
using CrawlerConsole.Api.Validation;

namespace CrawlerConsole.Api.Endpoints;

public static class MapEndpoints
{
    public static IEndpointRouteBuilder MapMapEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/map", MapAsync)
            .WithName("mapWebsite");

        return endpoints;
    }

    private static async Task<IResult> MapAsync(
        MapRequest? request,
        UrlSafetyValidator urlSafetyValidator,
        IFirecrawlClient firecrawlClient,
        CancellationToken cancellationToken)
    {
        var input = RequestValidator.Validate(request);
        var safeUri = await urlSafetyValidator.ValidateAsync(input.Url, cancellationToken);
        var result = await firecrawlClient.MapAsync(
            input with { Url = safeUri.AbsoluteUri },
            cancellationToken);

        return Results.Ok(SuccessResponse<MapResult>.From(result));
    }
}
