using CrawlerConsole.Api.Contracts;
using CrawlerConsole.Api.Firecrawl;

namespace CrawlerConsole.Api.Endpoints;

public static class HealthEndpoints
{
    private const string FirecrawlVersion = "v2.11.162";

    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/health/live", () =>
                Results.Ok(SuccessResponse<LiveData>.From(new LiveData("ok"))))
            .WithName("getLiveness");

        endpoints.MapGet("/api/health", GetHealthAsync)
            .WithName("getHealth");

        return endpoints;
    }

    private static async Task<IResult> GetHealthAsync(
        IFirecrawlClient firecrawlClient,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var isReady = await firecrawlClient.IsReadyAsync(cancellationToken);
        var data = new HealthData(
            "ok",
            isReady ? "ok" : "unavailable",
            FirecrawlVersion,
            timeProvider.GetUtcNow());

        return Results.Ok(SuccessResponse<HealthData>.From(data));
    }
}
