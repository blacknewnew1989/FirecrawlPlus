using System.Net;
using System.Diagnostics;
using System.Text;
using CrawlerConsole.Api.Configuration;
using CrawlerConsole.Api.Errors;
using CrawlerConsole.Api.Safety;
using Microsoft.Extensions.Logging.Abstractions;

namespace CrawlerConsole.Api.Tests;

public sealed class ProxyAwareDnsResolverTests
{
    private static readonly IPAddress SyntheticAddress = IPAddress.Parse("198.18.1.65");

    [Fact]
    public void ProductionHandler_DisablesRedirectsCookiesAndCredentials()
    {
        using var handler = DnsOverHttpsPrimaryHandler.Create();

        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseCookies);
        Assert.False(handler.PreAuthenticate);
        Assert.Null(handler.Credentials);
        Assert.Null(handler.DefaultProxyCredentials);
    }

    [Fact]
    public async Task NormalSystemDnsAnswer_DoesNotUseDoh()
    {
        var publicAddress = IPAddress.Parse("93.184.216.34");
        var systemResolver = new FakeSystemDnsResolver(publicAddress);
        var dohCallCount = 0;
        var resolver = CreateResolver(
            systemResolver,
            (_, _) =>
            {
                dohCallCount++;
                throw new InvalidOperationException("DoH must not be called.");
            });

        var addresses = await resolver.ResolveAsync("example.com", CancellationToken.None);

        Assert.Equal(new[] { publicAddress }, addresses);
        Assert.Equal(1, systemResolver.CallCount);
        Assert.Equal(0, dohCallCount);
    }

    [Fact]
    public async Task SyntheticSystemDnsAnswer_UsesPublicDohAnswers()
    {
        var systemResolver = new FakeSystemDnsResolver(SyntheticAddress);
        var resolver = CreateResolver(systemResolver, SuccessfulDohResponse);

        var addresses = await resolver.ResolveAsync("example.com", CancellationToken.None);

        Assert.Equal(
            new[] { IPAddress.Parse("93.184.216.34"), IPAddress.Parse("2606:4700:4700::1111") },
            addresses);
    }

    [Fact]
    public async Task MixedSyntheticAndPrivateSystemAnswers_DoNotUseDohAndAreRejected()
    {
        var systemResolver = new FakeSystemDnsResolver(SyntheticAddress, IPAddress.Parse("10.0.0.8"));
        var dohCallCount = 0;
        var resolver = CreateResolver(
            systemResolver,
            (_, _) =>
            {
                dohCallCount++;
                throw new InvalidOperationException("DoH must not be called.");
            });
        var validator = CreateValidator(resolver);

        var exception = await Assert.ThrowsAsync<ApiException>(
            () => validator.ValidateAsync("https://example.com", CancellationToken.None));

        Assert.Equal(ApiErrorCodes.UrlNotAllowed, exception.Code);
        Assert.Equal(0, dohCallCount);
    }

    [Fact]
    public async Task PrivateDohAnswer_IsRejectedByPublicAddressRules()
    {
        var resolver = CreateResolver(
            new FakeSystemDnsResolver(SyntheticAddress),
            (request, _) => JsonResponse(IsIpv4Query(request)
                ? """{"Status":0,"Answer":[{"type":1,"data":"10.0.0.8"}]}"""
                : """{"Status":0}"""));
        var validator = CreateValidator(resolver);

        var exception = await Assert.ThrowsAsync<ApiException>(
            () => validator.ValidateAsync("https://example.com", CancellationToken.None));

        Assert.Equal(ApiErrorCodes.UrlNotAllowed, exception.Code);
    }

    [Theory]
    [InlineData("not-json", HttpStatusCode.OK)]
    [InlineData("{\"Status\":2}", HttpStatusCode.OK)]
    [InlineData("{\"Status\":0}", HttpStatusCode.BadGateway)]
    [InlineData("{\"Status\":0}", HttpStatusCode.Redirect)]
    public async Task FailedDohVerification_RetainsBlockedSyntheticAnswer(
        string body,
        HttpStatusCode statusCode)
    {
        var resolver = CreateResolver(
            new FakeSystemDnsResolver(SyntheticAddress),
            (_, _) => JsonResponse(body, statusCode));
        var validator = CreateValidator(resolver);

        var exception = await Assert.ThrowsAsync<ApiException>(
            () => validator.ValidateAsync("https://example.com", CancellationToken.None));

        Assert.Equal(ApiErrorCodes.UrlNotAllowed, exception.Code);
    }

    [Fact]
    public async Task EmptyDohResults_RetainBlockedSyntheticAnswer()
    {
        var resolver = CreateResolver(
            new FakeSystemDnsResolver(SyntheticAddress),
            (_, _) => JsonResponse("""{"Status":0}"""));
        var validator = CreateValidator(resolver);

        var exception = await Assert.ThrowsAsync<ApiException>(
            () => validator.ValidateAsync("https://example.com", CancellationToken.None));

        Assert.Equal(ApiErrorCodes.UrlNotAllowed, exception.Code);
    }

    [Fact]
    public async Task TimedOutDohVerification_RetainsBlockedSyntheticAnswer()
    {
        var resolver = CreateResolver(
            new FakeSystemDnsResolver(SyntheticAddress),
            async (_, cancellationToken) =>
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                throw new InvalidOperationException("Unreachable.");
            },
            TimeSpan.FromMilliseconds(20));
        var validator = CreateValidator(resolver);

        var exception = await Assert.ThrowsAsync<ApiException>(
            () => validator.ValidateAsync("https://example.com", CancellationToken.None));

        Assert.Equal(ApiErrorCodes.UrlNotAllowed, exception.Code);
    }

    [Fact]
    public async Task IpLiteral_DoesNotUseSystemDnsOrDoh()
    {
        var systemResolver = new FakeSystemDnsResolver(SyntheticAddress);
        var dohCallCount = 0;
        var resolver = CreateResolver(
            systemResolver,
            (_, _) =>
            {
                dohCallCount++;
                throw new InvalidOperationException("DoH must not be called.");
            });

        var addresses = await resolver.ResolveAsync("93.184.216.34", CancellationToken.None);

        Assert.Equal(new[] { IPAddress.Parse("93.184.216.34") }, addresses);
        Assert.Equal(0, systemResolver.CallCount);
        Assert.Equal(0, dohCallCount);
    }

    [Fact]
    public async Task UrlValidatorChecksIpLiteralWithoutCallingResolver()
    {
        var dnsCallCount = 0;
        var validator = CreateValidator(new CountingDnsResolver(() => dnsCallCount++));

        var exception = await Assert.ThrowsAsync<ApiException>(
            () => validator.ValidateAsync("http://127.0.0.1", CancellationToken.None));

        Assert.Equal(ApiErrorCodes.UrlNotAllowed, exception.Code);
        Assert.Equal(0, dnsCallCount);
    }

    [Fact]
    public async Task SystemDnsThatIgnoresCancellation_IsBoundedBySafetyDeadline()
    {
        var systemResolver = new NeverCompletingSystemDnsResolver();
        var resolver = CreateResolver(
            systemResolver,
            (_, _) => throw new InvalidOperationException("DoH must not be called."),
            TimeSpan.FromMilliseconds(40));
        var stopwatch = Stopwatch.StartNew();

        var exception = await Assert.ThrowsAsync<DnsResolutionTimeoutException>(
            () => resolver.ResolveAsync("example.com", CancellationToken.None));

        stopwatch.Stop();
        Assert.NotNull(exception.InnerException);
        Assert.Equal(1, systemResolver.CallCount);
        Assert.InRange(stopwatch.Elapsed, TimeSpan.FromMilliseconds(20), TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task SyntheticSystemDnsAndHangingDoh_ShareOneOverallDeadline()
    {
        var systemResolver = new CapturingSystemDnsResolver(SyntheticAddress);
        var dohCancellationToken = CancellationToken.None;
        var resolver = CreateResolver(
            systemResolver,
            async (_, cancellationToken) =>
            {
                dohCancellationToken = cancellationToken;
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                throw new InvalidOperationException("Unreachable.");
            },
            TimeSpan.FromMilliseconds(60));

        await Assert.ThrowsAsync<DnsResolutionTimeoutException>(
            () => resolver.ResolveAsync("example.com", CancellationToken.None));

        Assert.True(systemResolver.ObservedToken.CanBeCanceled);
        Assert.True(systemResolver.ObservedToken.IsCancellationRequested);
        Assert.True(dohCancellationToken.CanBeCanceled);
        Assert.True(dohCancellationToken.IsCancellationRequested);
    }

    [Fact]
    public async Task ClientCancellation_RemainsOperationCancellation()
    {
        var resolver = CreateResolver(
            new NeverCompletingSystemDnsResolver(),
            (_, _) => throw new InvalidOperationException("DoH must not be called."),
            TimeSpan.FromSeconds(1));
        using var cancellationSource = new CancellationTokenSource(TimeSpan.FromMilliseconds(30));

        var exception = await Record.ExceptionAsync(
            () => resolver.ResolveAsync("example.com", cancellationSource.Token));

        Assert.IsAssignableFrom<OperationCanceledException>(exception);
        Assert.IsNotType<DnsResolutionTimeoutException>(exception);
    }

    private static ProxyAwareDnsResolver CreateResolver(
        ISystemDnsResolver systemResolver,
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler,
        TimeSpan? timeout = null)
    {
        var httpClient = new HttpClient(new StubHttpMessageHandler(handler))
        {
            BaseAddress = new Uri("https://dns.google/"),
            Timeout = Timeout.InfiniteTimeSpan,
        };

        return new ProxyAwareDnsResolver(
            httpClient,
            systemResolver,
            new DnsResolverOptions
            {
                BaseUri = httpClient.BaseAddress,
                Timeout = timeout ?? TimeSpan.FromSeconds(1),
            },
            NullLogger<ProxyAwareDnsResolver>.Instance);
    }

    private static UrlSafetyValidator CreateValidator(IDnsResolver resolver)
    {
        return new UrlSafetyValidator(
            resolver,
            new BackendOptions
            {
                MaxCrawlPages = 500,
                MaxCrawlDepth = 5,
                MaxCrawlConcurrency = 5,
            });
    }

    private static Task<HttpResponseMessage> SuccessfulDohResponse(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        return JsonResponse(IsIpv4Query(request)
            ? """{"Status":0,"Answer":[{"type":1,"data":"93.184.216.34"}]}"""
            : """{"Status":0,"Answer":[{"type":28,"data":"2606:4700:4700::1111"}]}""");
    }

    private static bool IsIpv4Query(HttpRequestMessage request)
    {
        return request.RequestUri?.Query.Contains("type=A&", StringComparison.Ordinal) == true;
    }

    private static Task<HttpResponseMessage> JsonResponse(
        string body,
        HttpStatusCode statusCode = HttpStatusCode.OK)
    {
        return Task.FromResult(new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        });
    }

    private sealed class CountingDnsResolver(Action onResolve) : IDnsResolver
    {
        public Task<IPAddress[]> ResolveAsync(string host, CancellationToken cancellationToken)
        {
            onResolve();
            return Task.FromResult(Array.Empty<IPAddress>());
        }
    }

    private sealed class CapturingSystemDnsResolver(params IPAddress[] addresses) : ISystemDnsResolver
    {
        public CancellationToken ObservedToken { get; private set; }

        public Task<IPAddress[]> ResolveAsync(
            string host,
            CancellationToken cancellationToken)
        {
            ObservedToken = cancellationToken;
            return Task.FromResult(addresses);
        }
    }
}
