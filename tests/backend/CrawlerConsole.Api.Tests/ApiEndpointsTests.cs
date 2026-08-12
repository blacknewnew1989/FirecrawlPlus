using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using CrawlerConsole.Api.Configuration;
using CrawlerConsole.Api.Errors;
using CrawlerConsole.Api.Safety;
using Microsoft.Extensions.Logging.Abstractions;

namespace CrawlerConsole.Api.Tests;

public sealed class ApiEndpointsTests
{
    [Fact]
    public async Task Liveness_ReturnsOnlyBackendStatus()
    {
        using var factory = new ApiApplicationFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/health/live");
        using var json = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(json.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal("ok", json.RootElement.GetProperty("data").GetProperty("status").GetString());
    }

    [Theory]
    [InlineData(true, "ok")]
    [InlineData(false, "unavailable")]
    public async Task Health_ReportsFirecrawlAvailabilityWithoutChangingHttpStatus(
        bool ready,
        string expectedStatus)
    {
        using var factory = new ApiApplicationFactory();
        factory.Firecrawl.Ready = ready;
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/health");
        using var json = await ReadJsonAsync(response);
        var data = json.RootElement.GetProperty("data");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("ok", data.GetProperty("api").GetString());
        Assert.Equal(expectedStatus, data.GetProperty("firecrawl").GetString());
        Assert.Equal("v2.11.162", data.GetProperty("firecrawlVersion").GetString());
        Assert.True(data.GetProperty("checkedAt").TryGetDateTimeOffset(out _));
    }

    [Fact]
    public async Task Scrape_UsesContractDefaultsAndReturnsStandardDocument()
    {
        using var factory = new ApiApplicationFactory();
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/scrape", new
        {
            url = "https://example.com",
        });
        using var json = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["markdown", "links"], factory.Firecrawl.LastScrapeInput!.Formats);
        Assert.Equal(60_000, factory.Firecrawl.LastScrapeInput.TimeoutMs);
        Assert.Equal(300_000, factory.Firecrawl.LastScrapeInput.MaxAgeMs);
        Assert.Equal(
            "https://example.com/",
            json.RootElement.GetProperty("data").GetProperty("metadata").GetProperty("sourceUrl").GetString());
    }

    [Fact]
    public async Task Map_ReturnsNormalizedLinksAndCount()
    {
        using var factory = new ApiApplicationFactory();
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/map", new
        {
            url = "https://example.com",
            search = "docs",
            limit = 10,
        });
        using var json = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("docs", factory.Firecrawl.LastMapInput!.Search);
        Assert.Equal(1, json.RootElement.GetProperty("data").GetProperty("count").GetInt32());
        Assert.Equal(JsonValueKind.Array, json.RootElement.GetProperty("data").GetProperty("links").ValueKind);
    }

    [Fact]
    public async Task CrawlCreateAndStatus_UseStableBffContract()
    {
        using var factory = new ApiApplicationFactory();
        using var client = factory.CreateClient();

        using var createResponse = await client.PostAsJsonAsync("/api/crawls", new
        {
            url = "https://example.com",
            limit = 10,
            maxDiscoveryDepth = 2,
            maxConcurrency = 2,
            includePaths = new[] { "^/docs/" },
            excludePaths = Array.Empty<string>(),
            onlyMainContent = true,
        });
        using var createJson = await ReadJsonAsync(createResponse);

        Assert.Equal(HttpStatusCode.OK, createResponse.StatusCode);
        Assert.Equal("job-123", createJson.RootElement.GetProperty("data").GetProperty("id").GetString());
        Assert.Equal(10, factory.Firecrawl.LastCrawlInput!.Limit);

        using var statusResponse = await client.GetAsync("/api/crawls/job-123");
        using var statusJson = await ReadJsonAsync(statusResponse);

        Assert.Equal(HttpStatusCode.OK, statusResponse.StatusCode);
        Assert.Equal("scraping", statusJson.RootElement.GetProperty("data").GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Array, statusJson.RootElement.GetProperty("data").GetProperty("pages").ValueKind);
    }

    [Theory]
    [InlineData("""{ "url": "https://example.com", "limit": 0 }""")]
    [InlineData("""{ "url": "https://example.com", "limit": 501 }""")]
    [InlineData("""{ "url": "https://example.com", "maxDiscoveryDepth": 6 }""")]
    [InlineData("""{ "url": "https://example.com", "maxConcurrency": 6 }""")]
    public async Task InvalidCrawlParameters_ReturnUnifiedValidationError(string body)
    {
        using var factory = new ApiApplicationFactory();
        using var client = factory.CreateClient();

        using var response = await PostJsonAsync(client, "/api/crawls", body);
        using var json = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertError(json.RootElement, ApiErrorCodes.ValidationError);
    }

    [Fact]
    public async Task PrivateUrl_Returns403WithUrlNotAllowedError()
    {
        using var factory = new ApiApplicationFactory();
        using var client = factory.CreateClient();

        using var response = await PostJsonAsync(
            client,
            "/api/scrape",
            """{ "url": "http://127.0.0.1" }""");
        using var json = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        AssertError(json.RootElement, ApiErrorCodes.UrlNotAllowed);
    }

    [Theory]
    [InlineData("{ not-json")]
    [InlineData("""{ "url": "https://example.com", "unexpected": true }""")]
    public async Task MalformedOrUnknownJson_ReturnsUnifiedError(string body)
    {
        using var factory = new ApiApplicationFactory();
        using var client = factory.CreateClient();

        using var response = await PostJsonAsync(client, "/api/scrape", body);
        using var json = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertError(json.RootElement, ApiErrorCodes.ValidationError);
    }

    [Fact]
    public async Task EmptyBody_ReturnsUnifiedValidationError()
    {
        using var factory = new ApiApplicationFactory();
        using var client = factory.CreateClient();

        using var response = await client.PostAsync(
            "/api/scrape",
            new StringContent(string.Empty, Encoding.UTF8, "application/json"));
        using var json = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertError(json.RootElement, ApiErrorCodes.ValidationError);
    }

    [Fact]
    public async Task OversizedBody_IsRejectedWithUnifiedError()
    {
        using var factory = new ApiApplicationFactory();
        using var client = factory.CreateClient();
        var body = "{\"url\":\"https://example.com\",\"padding\":\"" + new string('x', 70_000) + "\"}";

        using var response = await PostJsonAsync(client, "/api/scrape", body);
        using var json = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        AssertError(json.RootElement, ApiErrorCodes.ValidationError);
    }

    [Fact]
    public async Task UpstreamException_IsReturnedWithStableErrorShape()
    {
        using var factory = new ApiApplicationFactory();
        factory.Firecrawl.ScrapeException = new ApiExceptionFactory(() => new ApiException(
            StatusCodes.Status503ServiceUnavailable,
            ApiErrorCodes.FirecrawlUnavailable,
            "Firecrawl 未启动或无法连接。"));
        using var client = factory.CreateClient();

        using var response = await PostJsonAsync(
            client,
            "/api/scrape",
            """{ "url": "https://example.com" }""");
        using var json = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        AssertError(json.RootElement, ApiErrorCodes.FirecrawlUnavailable);
    }

    [Fact]
    public async Task InvalidCrawlId_ReturnsUnifiedValidationError()
    {
        using var factory = new ApiApplicationFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/crawls/bad$id");
        using var json = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertError(json.RootElement, ApiErrorCodes.ValidationError);
    }

    [Theory]
    [InlineData("/api/not-found", "GET", null, 404, ApiErrorCodes.NotFound)]
    [InlineData("/api/scrape", "GET", null, 405, ApiErrorCodes.MethodNotAllowed)]
    [InlineData(
        "/api/scrape",
        "POST",
        "text/plain",
        415,
        ApiErrorCodes.UnsupportedMediaType)]
    public async Task FrameworkApiFailures_ReturnUnifiedJson(
        string path,
        string method,
        string? mediaType,
        int expectedStatus,
        string expectedCode)
    {
        using var factory = new ApiApplicationFactory();
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (mediaType is not null)
        {
            request.Content = new StringContent(
                """{ "url": "https://example.com" }""",
                Encoding.UTF8,
                mediaType);
        }

        using var response = await client.SendAsync(request);
        using var json = await ReadJsonAsync(response);

        Assert.Equal(expectedStatus, (int)response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        AssertError(json.RootElement, expectedCode);
    }

    [Fact]
    public async Task DnsSafetyDeadline_Returns403JsonWithoutCallingFirecrawl()
    {
        using var dohClient = new HttpClient(new StubHttpMessageHandler((_, _) =>
            throw new InvalidOperationException("DoH must not be called before system DNS completes.")))
        {
            BaseAddress = new Uri("https://dns.google/"),
            Timeout = Timeout.InfiniteTimeSpan,
        };
        var systemResolver = new NeverCompletingSystemDnsResolver();
        var resolver = new ProxyAwareDnsResolver(
            dohClient,
            systemResolver,
            new DnsResolverOptions
            {
                BaseUri = dohClient.BaseAddress,
                Timeout = TimeSpan.FromMilliseconds(40),
            },
            NullLogger<ProxyAwareDnsResolver>.Instance);
        using var factory = new ApiApplicationFactory
        {
            DnsResolver = resolver,
        };
        using var client = factory.CreateClient();

        using var response = await PostJsonAsync(
            client,
            "/api/scrape",
            """{ "url": "https://example.com" }""");
        using var json = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        AssertError(json.RootElement, ApiErrorCodes.UrlNotAllowed);
        Assert.Contains(
            "无法在安全时限内确认该域名解析到公网地址",
            json.RootElement.GetProperty("error").GetProperty("message").GetString());
        Assert.Equal(1, systemResolver.CallCount);
        Assert.Equal(0, factory.Firecrawl.ScrapeCallCount);
    }

    private static async Task<HttpResponseMessage> PostJsonAsync(HttpClient client, string path, string body)
    {
        return await client.PostAsync(
            path,
            new StringContent(body, Encoding.UTF8, "application/json"));
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        await using var stream = await response.Content.ReadAsStreamAsync();
        return await JsonDocument.ParseAsync(stream);
    }

    private static void AssertError(JsonElement root, string expectedCode)
    {
        Assert.False(root.GetProperty("success").GetBoolean());
        var error = root.GetProperty("error");
        Assert.Equal(expectedCode, error.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(error.GetProperty("message").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(error.GetProperty("traceId").GetString()));
        Assert.True(error.TryGetProperty("details", out _));
    }
}
