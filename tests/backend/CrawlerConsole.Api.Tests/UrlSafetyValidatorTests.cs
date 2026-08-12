using System.Net;
using CrawlerConsole.Api.Configuration;
using CrawlerConsole.Api.Errors;
using CrawlerConsole.Api.Safety;

namespace CrawlerConsole.Api.Tests;

public sealed class UrlSafetyValidatorTests
{
    [Fact]
    public async Task PublicHttpsDomain_IsAllowed_WithInjectedDnsResolver()
    {
        var validator = CreateValidator(IPAddress.Parse("93.184.216.34"));

        var uri = await validator.ValidateAsync("https://example.com/path", CancellationToken.None);

        Assert.Equal("https://example.com/path", uri.AbsoluteUri);
    }

    [Theory]
    [InlineData("http://localhost")]
    [InlineData("http://service.local")]
    [InlineData("http://127.0.0.1")]
    [InlineData("http://127.1")]
    [InlineData("http://2130706433")]
    [InlineData("http://0x7f000001")]
    [InlineData("http://0177.0.0.1")]
    [InlineData("http://[::1]")]
    [InlineData("http://10.0.0.1")]
    [InlineData("http://172.16.0.1")]
    [InlineData("http://192.168.1.1")]
    [InlineData("http://169.254.169.254")]
    [InlineData("http://198.18.0.1")]
    [InlineData("http://224.0.0.1")]
    public async Task LocalPrivateAndReservedAddresses_AreRejected(string url)
    {
        var validator = CreateValidator();

        var exception = await Assert.ThrowsAsync<ApiException>(
            () => validator.ValidateAsync(url, CancellationToken.None));

        Assert.Equal(StatusCodes.Status403Forbidden, exception.StatusCode);
        Assert.Equal(ApiErrorCodes.UrlNotAllowed, exception.Code);
    }

    [Theory]
    [InlineData("http://[2001:db8::1]")]
    [InlineData("http://[2001::1]")]
    [InlineData("http://[2001:2::1]")]
    [InlineData("http://[2002:0a00:0001::1]")]
    [InlineData("http://[3fff::1]")]
    [InlineData("http://[fe80::1]")]
    [InlineData("http://[ff02::1]")]
    public async Task Ipv6ReservedTransitionAndLocalRanges_AreRejected(string url)
    {
        var validator = CreateValidator();

        var exception = await Assert.ThrowsAsync<ApiException>(
            () => validator.ValidateAsync(url, CancellationToken.None));

        Assert.Equal(ApiErrorCodes.UrlNotAllowed, exception.Code);
    }

    [Fact]
    public async Task PublicIpv6Address_IsAllowed()
    {
        var validator = CreateValidator();

        var uri = await validator.ValidateAsync(
            "https://[2606:4700:4700::1111]",
            CancellationToken.None);

        Assert.Equal("2606:4700:4700::1111", uri.IdnHost.Trim('[', ']'));
    }

    [Fact]
    public async Task AnyPrivateDnsAnswer_RejectsTheDomain()
    {
        var validator = CreateValidator(
            IPAddress.Parse("93.184.216.34"),
            IPAddress.Parse("10.0.0.5"));

        var exception = await Assert.ThrowsAsync<ApiException>(
            () => validator.ValidateAsync("https://example.com", CancellationToken.None));

        Assert.Equal(ApiErrorCodes.UrlNotAllowed, exception.Code);
    }

    [Theory]
    [InlineData("file:///etc/passwd")]
    [InlineData("ftp://example.com/file")]
    [InlineData("not-a-url")]
    public async Task UnsupportedOrMalformedUrls_ReturnInvalidUrl(string url)
    {
        var validator = CreateValidator();

        var exception = await Assert.ThrowsAsync<ApiException>(
            () => validator.ValidateAsync(url, CancellationToken.None));

        Assert.Equal(StatusCodes.Status400BadRequest, exception.StatusCode);
        Assert.Equal(ApiErrorCodes.InvalidUrl, exception.Code);
    }

    [Fact]
    public async Task CredentialsInUrl_AreRejected()
    {
        var validator = CreateValidator();

        var exception = await Assert.ThrowsAsync<ApiException>(
            () => validator.ValidateAsync("https://user:password@example.com", CancellationToken.None));

        Assert.Equal(ApiErrorCodes.UrlNotAllowed, exception.Code);
    }

    [Fact]
    public async Task OverlongUrl_IsRejectedBeforeDnsResolution()
    {
        var validator = CreateValidator();
        var url = "https://example.com/" + new string('a', 2_100);

        var exception = await Assert.ThrowsAsync<ApiException>(
            () => validator.ValidateAsync(url, CancellationToken.None));

        Assert.Equal(ApiErrorCodes.InvalidUrl, exception.Code);
    }

    [Fact]
    public async Task NonStandardPort_IsRejected()
    {
        var validator = CreateValidator();

        var exception = await Assert.ThrowsAsync<ApiException>(
            () => validator.ValidateAsync("https://example.com:8080", CancellationToken.None));

        Assert.Equal(ApiErrorCodes.UrlNotAllowed, exception.Code);
    }

    private static UrlSafetyValidator CreateValidator(params IPAddress[] addresses)
    {
        return new UrlSafetyValidator(
            new FakeDnsResolver(addresses),
            new BackendOptions
            {
                MaxCrawlPages = 500,
                MaxCrawlDepth = 5,
                MaxCrawlConcurrency = 5,
            });
    }
}
