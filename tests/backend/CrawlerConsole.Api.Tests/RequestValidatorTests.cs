using CrawlerConsole.Api.Configuration;
using CrawlerConsole.Api.Contracts;
using CrawlerConsole.Api.Errors;
using CrawlerConsole.Api.Validation;

namespace CrawlerConsole.Api.Tests;

public sealed class RequestValidatorTests
{
    public static TheoryData<int, int, int> InvalidCrawlBounds => new()
    {
        { 0, 2, 2 },
        { 501, 2, 2 },
        { 50, 6, 2 },
        { 50, 2, 6 },
    };

    public static TheoryData<int> InvalidTimeouts => new() { 4_999, 60_001 };

    public static TheoryData<long> InvalidCacheAges => new() { -1, 604_800_001 };

    [Theory]
    [MemberData(nameof(InvalidCrawlBounds))]
    public void CrawlBoundsOutsideContract_AreRejected(int limit, int depth, int concurrency)
    {
        var request = new CrawlStartRequest
        {
            Url = "https://example.com",
            Limit = limit,
            MaxDiscoveryDepth = depth,
            MaxConcurrency = concurrency,
        };

        var exception = Assert.Throws<ApiException>(() => RequestValidator.Validate(request, CreateOptions()));

        Assert.Equal(ApiErrorCodes.ValidationError, exception.Code);
    }

    [Theory]
    [MemberData(nameof(InvalidTimeouts))]
    public void ScrapeTimeoutOutsideContract_IsRejected(int timeoutMs)
    {
        var request = new ScrapeRequest
        {
            Url = "https://example.com",
            TimeoutMs = timeoutMs,
        };

        var exception = Assert.Throws<ApiException>(() => RequestValidator.Validate(request));

        Assert.Equal(ApiErrorCodes.ValidationError, exception.Code);
    }

    [Fact]
    public void UnknownFormat_IsRejected()
    {
        var request = new ScrapeRequest
        {
            Url = "https://example.com",
            Formats = ["markdown", "screenshot"],
        };

        var exception = Assert.Throws<ApiException>(() => RequestValidator.Validate(request));

        Assert.Equal(ApiErrorCodes.ValidationError, exception.Code);
    }

    [Theory]
    [MemberData(nameof(InvalidCacheAges))]
    public void ScrapeCacheAgeOutsideContract_IsRejected(long maxAgeMs)
    {
        var request = new ScrapeRequest
        {
            Url = "https://example.com",
            MaxAgeMs = maxAgeMs,
        };

        var exception = Assert.Throws<ApiException>(() => RequestValidator.Validate(request));

        Assert.Equal(ApiErrorCodes.ValidationError, exception.Code);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5001)]
    public void MapLimitOutsideContract_IsRejected(int limit)
    {
        var request = new MapRequest
        {
            Url = "https://example.com",
            Limit = limit,
        };

        var exception = Assert.Throws<ApiException>(() => RequestValidator.Validate(request));

        Assert.Equal(ApiErrorCodes.ValidationError, exception.Code);
    }

    [Fact]
    public void DuplicateFormats_AreRejected()
    {
        var request = new ScrapeRequest
        {
            Url = "https://example.com",
            Formats = ["markdown", "markdown"],
        };

        var exception = Assert.Throws<ApiException>(() => RequestValidator.Validate(request));

        Assert.Equal(ApiErrorCodes.ValidationError, exception.Code);
    }

    [Fact]
    public void PathRuleCountAndLength_AreBounded()
    {
        var tooMany = Enumerable.Range(0, 21).Select(index => $"/p/{index}").ToArray();
        var request = new CrawlStartRequest
        {
            Url = "https://example.com",
            IncludePaths = tooMany,
        };

        var exception = Assert.Throws<ApiException>(() => RequestValidator.Validate(request, CreateOptions()));

        Assert.Equal(ApiErrorCodes.ValidationError, exception.Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("contains/slash")]
    [InlineData("contains space")]
    public void InvalidCrawlId_IsRejected(string id)
    {
        var exception = Assert.Throws<ApiException>(() => RequestValidator.ValidateCrawlId(id));

        Assert.Equal(ApiErrorCodes.ValidationError, exception.Code);
    }

    private static BackendOptions CreateOptions()
    {
        return new BackendOptions
        {
            MaxCrawlPages = 500,
            MaxCrawlDepth = 5,
            MaxCrawlConcurrency = 5,
        };
    }
}
