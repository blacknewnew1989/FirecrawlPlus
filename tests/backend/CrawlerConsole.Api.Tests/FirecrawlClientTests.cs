using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using CrawlerConsole.Api.Contracts;
using CrawlerConsole.Api.Errors;
using CrawlerConsole.Api.Firecrawl;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace CrawlerConsole.Api.Tests;

public sealed class FirecrawlClientTests
{
    [Theory]
    [InlineData("sourceURL")]
    [InlineData("sourceUrl")]
    public async Task Scrape_NormalizesSourceUrlVariants(string sourceProperty)
    {
        var client = CreateClient((_, _) => JsonResponseAsync($$"""
            {
              "success": true,
              "data": {
                "markdown": "# Page",
                "links": ["/about"],
                "metadata": {
                  "title": "Page",
                  "{{sourceProperty}}": "https://example.com/page",
                  "statusCode": 200
                }
              }
            }
            """));

        var result = await client.ScrapeAsync(DefaultScrapeInput(), CancellationToken.None);

        Assert.Equal("https://example.com/page", result.Metadata.SourceUrl);
        Assert.Equal("# Page", result.Markdown);
        Assert.Equal(200, result.Metadata.StatusCode);
    }

    [Fact]
    public async Task Scrape_MissingMetadata_UsesRequestedUrlAndEmptyOptionalFields()
    {
        var client = CreateClient((_, _) => JsonResponseAsync("""
            { "success": true, "data": { "markdown": "content" } }
            """));

        var result = await client.ScrapeAsync(DefaultScrapeInput(), CancellationToken.None);

        Assert.Equal("https://example.com/", result.Metadata.SourceUrl);
        Assert.Empty(result.Links);
        Assert.Null(result.Metadata.Title);
    }

    [Fact]
    public async Task Map_ParsesStringAndObjectLinks()
    {
        var client = CreateClient((_, _) => JsonResponseAsync("""
            {
              "success": true,
              "links": [
                "https://example.com/a",
                { "url": "https://example.com/b", "title": "B", "description": "Second" }
              ]
            }
            """));

        var result = await client.MapAsync(
            new MapInput("https://example.com/", "api", 500),
            CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.Null(result.Links[0].Title);
        Assert.Equal("B", result.Links[1].Title);
    }

    [Fact]
    public async Task Scrape_MapsTimeoutAndCacheFieldNamesForFirecrawl()
    {
        string? requestJson = null;
        var client = CreateClient(async (request, cancellationToken) =>
        {
            requestJson = await request.Content!.ReadAsStringAsync(cancellationToken);
            return JsonResponse("""
                { "success": true, "data": { "metadata": { "sourceURL": "https://example.com/" } } }
                """);
        });

        await client.ScrapeAsync(
            new ScrapeInput("https://example.com/", ["markdown", "links"], true, 12_000, 42_000),
            CancellationToken.None);

        using var document = JsonDocument.Parse(requestJson!);
        var root = document.RootElement;
        Assert.Equal(12_000, root.GetProperty("timeout").GetInt32());
        Assert.Equal(42_000, root.GetProperty("maxAge").GetInt64());
        Assert.False(root.TryGetProperty("timeoutMs", out _));
        Assert.False(root.TryGetProperty("maxAgeMs", out _));
    }

    [Fact]
    public async Task StartCrawl_SendsBoundedTopLevelOptionsAndNestedScrapeOptions()
    {
        string? requestJson = null;
        var client = CreateClient(async (request, cancellationToken) =>
        {
            requestJson = await request.Content!.ReadAsStringAsync(cancellationToken);
            return JsonResponse("""
                { "success": true, "id": "job-123", "url": "http://firecrawl/v2/crawl/job-123" }
                """);
        });

        var result = await client.StartCrawlAsync(
            new CrawlStartInput(
                "https://example.com/",
                10,
                2,
                3,
                ["^/docs/"],
                ["/login"],
                true),
            CancellationToken.None);

        Assert.Equal("/api/crawls/job-123", result.StatusUrl);
        using var document = JsonDocument.Parse(requestJson!);
        var root = document.RootElement;
        Assert.Equal(10, root.GetProperty("limit").GetInt32());
        Assert.Equal(2, root.GetProperty("maxDiscoveryDepth").GetInt32());
        Assert.Equal(3, root.GetProperty("maxConcurrency").GetInt32());
        Assert.True(root.GetProperty("scrapeOptions").GetProperty("onlyMainContent").GetBoolean());
        Assert.Equal(
            ["markdown", "links"],
            root.GetProperty("scrapeOptions").GetProperty("formats")
                .EnumerateArray().Select(item => item.GetString()!).ToArray());
    }

    [Fact]
    public async Task CrawlStatus_NormalizesPagesAndFailedTerminalResponse()
    {
        var client = CreateClient((_, _) => JsonResponseAsync("""
            {
              "success": false,
              "status": "failed",
              "error": "robots denied",
              "completed": 1,
              "total": 2,
              "data": [
                {
                  "markdown": "# One",
                  "metadata": { "sourceURL": "https://example.com/one" }
                }
              ]
            }
            """));

        var result = await client.GetCrawlStatusAsync("job-123", CancellationToken.None);

        Assert.Equal("failed", result.Status);
        Assert.Equal("robots denied", result.Error);
        Assert.Single(result.Pages);
        Assert.Equal("https://example.com/one", result.Pages[0].Metadata.SourceUrl);
    }

    [Fact]
    public async Task CompletedCrawl_FollowsValidatedSameOriginPaginationAndAggregatesPages()
    {
        var calls = 0;
        var client = CreateClient((request, _) =>
        {
            calls++;
            return request.RequestUri!.Query.Length == 0
                ? JsonResponseAsync("""
                    {
                      "success": true,
                      "status": "completed",
                      "completed": 2,
                      "total": 2,
                      "next": "http://firecrawl.test/v2/crawl/job-123?skip=1&limit=100",
                      "data": [
                        { "markdown": "one", "metadata": { "sourceURL": "https://example.com/one" } }
                      ]
                    }
                    """)
                : JsonResponseAsync("""
                    {
                      "success": true,
                      "status": "completed",
                      "completed": 2,
                      "total": 2,
                      "data": [
                        { "markdown": "two", "metadata": { "sourceURL": "https://example.com/two" } }
                      ]
                    }
                    """);
        });

        var result = await client.GetCrawlStatusAsync("job-123", CancellationToken.None);

        Assert.Equal(2, calls);
        Assert.Equal(2, result.Pages.Count);
        Assert.Equal("https://example.com/two", result.Pages[1].Metadata.SourceUrl);
        Assert.Null(result.Next);
    }

    [Theory]
    [InlineData("http://attacker.test/v2/crawl/job-123?skip=100")]
    [InlineData("http://firecrawl.test/v2/crawl/other-job?skip=100")]
    [InlineData("http://firecrawl.test/v2/crawl/job-123?skip=501")]
    [InlineData("http://firecrawl.test/v2/crawl/job-123?skip=400")]
    [InlineData("http://firecrawl.test/v2/crawl/job-123?skip=100&extra=true")]
    public async Task CompletedCrawl_RejectsUntrustedOrOutOfBoundsNextUrl(string next)
    {
        var client = CreateClient((_, _) => JsonResponseAsync($$"""
            {
              "success": true,
              "status": "completed",
              "completed": 1,
              "total": 2,
              "next": "{{next}}",
              "data": [
                { "markdown": "one", "metadata": { "sourceURL": "https://example.com/one" } }
              ]
            }
            """));

        var exception = await Assert.ThrowsAsync<ApiException>(
            () => client.GetCrawlStatusAsync("job-123", CancellationToken.None));

        Assert.Equal(ApiErrorCodes.UpstreamInvalidResponse, exception.Code);
    }

    [Fact]
    public async Task CompletedCrawl_RejectsRepeatedNextUrl()
    {
        var calls = 0;
        const string next = "http://firecrawl.test/v2/crawl/job-123?skip=1";
        var client = CreateClient((_, _) =>
        {
            calls++;
            return calls == 1
                ? JsonResponseAsync($$"""
                    {
                      "success": true,
                      "status": "completed",
                      "completed": 1,
                      "total": 2,
                      "next": "{{next}}",
                      "data": [
                        { "markdown": "one", "metadata": { "sourceURL": "https://example.com/one" } }
                      ]
                    }
                    """)
                : JsonResponseAsync($$"""
                    {
                      "success": true,
                      "status": "completed",
                      "completed": 1,
                      "total": 2,
                      "next": "{{next}}",
                      "data": []
                    }
                    """);
        });

        var exception = await Assert.ThrowsAsync<ApiException>(
            () => client.GetCrawlStatusAsync("job-123", CancellationToken.None));

        Assert.Equal(2, calls);
        Assert.Equal(ApiErrorCodes.UpstreamInvalidResponse, exception.Code);
    }

    [Fact]
    public async Task InProgressCrawl_DoesNotFollowOrExposeUpstreamNextUrl()
    {
        var calls = 0;
        var client = CreateClient((_, _) =>
        {
            calls++;
            return JsonResponseAsync("""
                {
                  "success": true,
                  "status": "scraping",
                  "completed": 100,
                  "total": 200,
                  "next": "http://firecrawl.test/v2/crawl/job-123?skip=100",
                  "data": []
                }
                """);
        });

        var result = await client.GetCrawlStatusAsync("job-123", CancellationToken.None);

        Assert.Equal(1, calls);
        Assert.Null(result.Next);
    }

    [Fact]
    public async Task NonJsonResponse_ReturnsUpstreamInvalidResponse()
    {
        var client = CreateClient((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("upstream crashed", Encoding.UTF8, "text/plain"),
        }));

        var exception = await Assert.ThrowsAsync<ApiException>(
            () => client.ScrapeAsync(DefaultScrapeInput(), CancellationToken.None));

        Assert.Equal(StatusCodes.Status502BadGateway, exception.StatusCode);
        Assert.Equal(ApiErrorCodes.UpstreamInvalidResponse, exception.Code);
    }

    [Fact]
    public async Task LogicalScrapeTimeout_ReturnsGatewayTimeout()
    {
        var client = CreateClient((_, _) => JsonResponseAsync("""
            { "success": false, "code": "SCRAPE_TIMEOUT", "error": "Timed out" }
            """));

        var exception = await Assert.ThrowsAsync<ApiException>(
            () => client.ScrapeAsync(DefaultScrapeInput(), CancellationToken.None));

        Assert.Equal(StatusCodes.Status504GatewayTimeout, exception.StatusCode);
        Assert.Equal(ApiErrorCodes.RequestTimeout, exception.Code);
    }

    [Fact]
    public async Task HttpServiceUnavailable_ReturnsFirecrawlUnavailable()
    {
        var client = CreateClient((_, _) => JsonResponseAsync(
            """{ "success": false, "error": "service unavailable" }""",
            HttpStatusCode.ServiceUnavailable));

        var exception = await Assert.ThrowsAsync<ApiException>(
            () => client.MapAsync(new MapInput("https://example.com/", null, 500), CancellationToken.None));

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, exception.StatusCode);
        Assert.Equal(ApiErrorCodes.FirecrawlUnavailable, exception.Code);
    }

    [Fact]
    public async Task ConnectionFailure_ReturnsFirecrawlUnavailable()
    {
        var client = CreateClient((_, _) =>
            Task.FromException<HttpResponseMessage>(new HttpRequestException("connection refused")));

        var exception = await Assert.ThrowsAsync<ApiException>(
            () => client.MapAsync(new MapInput("https://example.com/", null, 500), CancellationToken.None));

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, exception.StatusCode);
        Assert.Equal(ApiErrorCodes.FirecrawlUnavailable, exception.Code);
    }

    [Fact]
    public async Task UpstreamTimeout_ReturnsGatewayTimeout()
    {
        var client = CreateClient(
            async (_, cancellationToken) =>
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                return JsonResponse("{}");
            },
            TimeSpan.FromMilliseconds(25));

        var exception = await Assert.ThrowsAsync<ApiException>(
            () => client.ScrapeAsync(DefaultScrapeInput(), CancellationToken.None));

        Assert.Equal(StatusCodes.Status504GatewayTimeout, exception.StatusCode);
        Assert.Equal(ApiErrorCodes.RequestTimeout, exception.Code);
    }

    [Fact]
    public async Task MissingCrawl_ReturnsCrawlNotFound()
    {
        var client = CreateClient((_, _) => JsonResponseAsync(
            """{ "success": false, "error": "Job not found" }""",
            HttpStatusCode.NotFound));

        var exception = await Assert.ThrowsAsync<ApiException>(
            () => client.GetCrawlStatusAsync("missing-job", CancellationToken.None));

        Assert.Equal(StatusCodes.Status404NotFound, exception.StatusCode);
        Assert.Equal(ApiErrorCodes.CrawlNotFound, exception.Code);
    }

    [Fact]
    public void ProductionHandler_DisablesRedirectsCookiesAndCredentials()
    {
        using var handler = FirecrawlPrimaryHandler.Create();

        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseCookies);
        Assert.False(handler.PreAuthenticate);
        Assert.Null(handler.Credentials);
        Assert.Null(handler.DefaultProxyCredentials);
    }

    [Theory]
    [InlineData(300)]
    [InlineData(301)]
    [InlineData(302)]
    [InlineData(303)]
    [InlineData(307)]
    [InlineData(308)]
    [InlineData(399)]
    public async Task RedirectStatusCodes_ReturnUpstreamInvalidResponseWithoutLeakingResponse(int statusCode)
    {
        const string secretBody = "cross-origin-secret";
        var client = CreateClient((_, _) => Task.FromResult(new HttpResponseMessage(
            (HttpStatusCode)statusCode)
        {
            Headers =
            {
                Location = new Uri("https://attacker.test/capture?secret=location-secret"),
            },
            Content = new StringContent(secretBody, Encoding.UTF8, "text/plain"),
        }));

        var exception = await Assert.ThrowsAsync<ApiException>(
            () => client.ScrapeAsync(DefaultScrapeInput(), CancellationToken.None));

        Assert.Equal(StatusCodes.Status502BadGateway, exception.StatusCode);
        Assert.Equal(ApiErrorCodes.UpstreamInvalidResponse, exception.Code);
        Assert.DoesNotContain("attacker.test", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(secretBody, exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("scrape")]
    [InlineData("map")]
    [InlineData("crawl-start")]
    [InlineData("crawl-status")]
    public async Task Redirects_AreRejectedForEveryFirecrawlOperation(string operation)
    {
        var client = CreateClient((_, _) => Task.FromResult(new HttpResponseMessage(
            HttpStatusCode.Redirect)
        {
            Headers =
            {
                Location = new Uri("http://firecrawl.test/other-path"),
            },
        }));

        var exception = await Assert.ThrowsAsync<ApiException>(
            () => InvokeOperationAsync(client, operation));

        Assert.Equal(StatusCodes.Status502BadGateway, exception.StatusCode);
        Assert.Equal(ApiErrorCodes.UpstreamInvalidResponse, exception.Code);
    }

    [Fact]
    public async Task ProductionHandler_CrossOriginRedirectReturns502JsonAndTargetReceivesZeroRequests()
    {
        await using var target = await LoopbackServer.StartAsync(async context =>
        {
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync("""
                {
                  "success": true,
                  "data": {
                    "markdown": "cross-origin-secret",
                    "metadata": { "sourceURL": "https://example.com/" }
                  }
                }
                """);
        });
        await using var origin = await LoopbackServer.StartAsync(context =>
        {
            context.Response.StatusCode = StatusCodes.Status302Found;
            context.Response.Headers.Location = new Uri(target.BaseUri, "capture").AbsoluteUri;
            return Task.CompletedTask;
        });
        using var handler = FirecrawlPrimaryHandler.Create();
        handler.UseProxy = false;
        using var upstreamHttpClient = new HttpClient(handler, disposeHandler: false)
        {
            BaseAddress = origin.BaseUri,
            Timeout = Timeout.InfiniteTimeSpan,
        };
        var realFirecrawlClient = new FirecrawlClient(
            upstreamHttpClient,
            new FirecrawlOptions
            {
                BaseUri = origin.BaseUri,
                RequestTimeout = TimeSpan.FromSeconds(5),
            },
            NullLogger<FirecrawlClient>.Instance);
        using var factory = new ApiApplicationFactory
        {
            FirecrawlOverride = realFirecrawlClient,
        };
        using var apiClient = factory.CreateClient();

        using var response = await apiClient.PostAsJsonAsync("/api/scrape", new
        {
            url = "https://example.com",
        });
        var responseBody = await response.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(responseBody);
        var error = json.RootElement.GetProperty("error");

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.False(json.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal(ApiErrorCodes.UpstreamInvalidResponse, error.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(error.GetProperty("traceId").GetString()));
        Assert.DoesNotContain(target.BaseUri.AbsoluteUri, responseBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("cross-origin-secret", responseBody, StringComparison.Ordinal);
        Assert.Equal(1, origin.RequestCount);
        Assert.Equal(0, target.RequestCount);
    }

    private static async Task InvokeOperationAsync(FirecrawlClient client, string operation)
    {
        switch (operation)
        {
            case "scrape":
                await client.ScrapeAsync(DefaultScrapeInput(), CancellationToken.None);
                break;
            case "map":
                await client.MapAsync(
                    new MapInput("https://example.com/", null, 500),
                    CancellationToken.None);
                break;
            case "crawl-start":
                await client.StartCrawlAsync(
                    new CrawlStartInput(
                        "https://example.com/",
                        10,
                        2,
                        2,
                        [],
                        [],
                        true),
                    CancellationToken.None);
                break;
            case "crawl-status":
                await client.GetCrawlStatusAsync("job-123", CancellationToken.None);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(operation), operation, null);
        }
    }

    private static ScrapeInput DefaultScrapeInput()
    {
        return new ScrapeInput(
            "https://example.com/",
            ["markdown", "links"],
            true,
            60_000,
            300_000);
    }

    private static FirecrawlClient CreateClient(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler,
        TimeSpan? timeout = null)
    {
        var httpClient = new HttpClient(new StubHttpMessageHandler(handler))
        {
            BaseAddress = new Uri("http://firecrawl.test/"),
            Timeout = Timeout.InfiniteTimeSpan,
        };

        return new FirecrawlClient(
            httpClient,
            new FirecrawlOptions
            {
                BaseUri = httpClient.BaseAddress,
                RequestTimeout = timeout ?? TimeSpan.FromSeconds(75),
            },
            NullLogger<FirecrawlClient>.Instance);
    }

    private static Task<HttpResponseMessage> JsonResponseAsync(
        string json,
        HttpStatusCode statusCode = HttpStatusCode.OK)
    {
        return Task.FromResult(JsonResponse(json, statusCode));
    }

    private static HttpResponseMessage JsonResponse(
        string json,
        HttpStatusCode statusCode = HttpStatusCode.OK)
    {
        return new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
    }

    private sealed class LoopbackServer : IAsyncDisposable
    {
        private readonly WebApplication _application;
        private readonly Func<HttpContext, Task> _handler;
        private int _requestCount;

        private LoopbackServer(WebApplication application, Func<HttpContext, Task> handler)
        {
            _application = application;
            _handler = handler;
        }

        public Uri BaseUri { get; private set; } = null!;

        public int RequestCount => Volatile.Read(ref _requestCount);

        public static async Task<LoopbackServer> StartAsync(Func<HttpContext, Task> handler)
        {
            var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
            {
                EnvironmentName = "Testing",
            });
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
            var application = builder.Build();
            var server = new LoopbackServer(application, handler);
            application.Run(server.HandleAsync);
            await application.StartAsync();

            var addresses = application.Services
                .GetRequiredService<IServer>()
                .Features
                .Get<IServerAddressesFeature>();
            var address = Assert.Single(addresses!.Addresses);
            server.BaseUri = new Uri(address.TrimEnd('/') + "/", UriKind.Absolute);
            return server;
        }

        public async ValueTask DisposeAsync()
        {
            await _application.StopAsync();
            await _application.DisposeAsync();
        }

        private async Task HandleAsync(HttpContext context)
        {
            Interlocked.Increment(ref _requestCount);
            await _handler(context);
        }
    }
}
