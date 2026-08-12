using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CrawlerConsole.Api.Contracts;
using CrawlerConsole.Api.Errors;

namespace CrawlerConsole.Api.Firecrawl;

public sealed class FirecrawlClient(
    HttpClient httpClient,
    FirecrawlOptions options,
    ILogger<FirecrawlClient> logger) : IFirecrawlClient
{
    private const int MaxCrawlDocuments = 500;

    private static readonly JsonSerializerOptions UpstreamJsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public async Task<PageDocument> ScrapeAsync(
        ScrapeInput request,
        CancellationToken cancellationToken)
    {
        var payload = new FirecrawlScrapeRequest(
            request.Url,
            request.Formats,
            request.OnlyMainContent,
            request.TimeoutMs,
            request.MaxAgeMs);
        var timeout = TimeSpan.FromMilliseconds(request.TimeoutMs + 5_000L);

        using var response = await SendJsonAsync(
            HttpMethod.Post,
            "v2/scrape",
            payload,
            Min(timeout, options.RequestTimeout),
            FirecrawlOperation.Scrape,
            cancellationToken);

        return FirecrawlResponseParser.ParseScrape(response.RootElement, request.Url);
    }

    public async Task<MapResult> MapAsync(MapInput request, CancellationToken cancellationToken)
    {
        var payload = new FirecrawlMapRequest(request.Url, request.Search, request.Limit);
        using var response = await SendJsonAsync(
            HttpMethod.Post,
            "v2/map",
            payload,
            options.RequestTimeout,
            FirecrawlOperation.Map,
            cancellationToken);

        return FirecrawlResponseParser.ParseMap(response.RootElement);
    }

    public async Task<CrawlStartResult> StartCrawlAsync(
        CrawlStartInput request,
        CancellationToken cancellationToken)
    {
        var payload = new FirecrawlCrawlRequest(
            request.Url,
            request.Limit,
            request.MaxDiscoveryDepth,
            request.MaxConcurrency,
            request.IncludePaths,
            request.ExcludePaths,
            new FirecrawlCrawlScrapeOptions(["markdown", "links"], request.OnlyMainContent));

        using var response = await SendJsonAsync(
            HttpMethod.Post,
            "v2/crawl",
            payload,
            options.RequestTimeout,
            FirecrawlOperation.StartCrawl,
            cancellationToken);

        return FirecrawlResponseParser.ParseCrawlStart(response.RootElement);
    }

    public async Task<CrawlStatusResult> GetCrawlStatusAsync(
        string id,
        CancellationToken cancellationToken)
    {
        using var overallTimeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        overallTimeoutSource.CancelAfter(options.RequestTimeout);

        try
        {
            var relativePath = $"v2/crawl/{Uri.EscapeDataString(id)}";
            using var response = await SendJsonAsync(
                HttpMethod.Get,
                relativePath,
                null,
                options.RequestTimeout,
                FirecrawlOperation.GetCrawlStatus,
                overallTimeoutSource.Token);

            var firstPage = FirecrawlResponseParser.ParseCrawlStatus(response.RootElement, id);
            if (firstPage.Status != "completed" || string.IsNullOrWhiteSpace(firstPage.Next))
            {
                // Never expose Firecrawl's internal absolute pagination URL to the browser.
                return firstPage with { Next = null };
            }

            return await AggregateCompletedCrawlAsync(
                id,
                firstPage,
                overallTimeoutSource.Token);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ApiException(
                StatusCodes.Status504GatewayTimeout,
                ApiErrorCodes.RequestTimeout,
                "读取完整 Crawl 结果时等待 Firecrawl 超时。",
                null,
                exception);
        }
    }

    public async Task<bool> IsReadyAsync(CancellationToken cancellationToken)
    {
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(Min(TimeSpan.FromSeconds(5), options.RequestTimeout));

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "v0/health/readiness");
            using var response = await httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                timeoutSource.Token);

            logger.LogInformation("Firecrawl readiness returned {StatusCode}", (int)response.StatusCode);
            return response.IsSuccessStatusCode;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Firecrawl readiness timed out");
            return false;
        }
        catch (HttpRequestException exception)
        {
            logger.LogWarning(exception, "Firecrawl readiness connection failed");
            return false;
        }
    }

    private async Task<JsonDocument> SendJsonAsync(
        HttpMethod method,
        string relativePath,
        object? payload,
        TimeSpan timeout,
        FirecrawlOperation operation,
        CancellationToken cancellationToken)
    {
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);

        try
        {
            using var request = new HttpRequestMessage(method, relativePath);
            if (payload is not null)
            {
                request.Content = JsonContent.Create(payload, options: UpstreamJsonOptions);
            }

            using var response = await httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                timeoutSource.Token);

            logger.LogInformation(
                "Firecrawl {Operation} returned {StatusCode}; traceId={TraceId}",
                operation,
                (int)response.StatusCode,
                Activity.Current?.Id ?? "unavailable");

            if (IsRedirect(response.StatusCode))
            {
                throw new ApiException(
                    StatusCodes.Status502BadGateway,
                    ApiErrorCodes.UpstreamInvalidResponse,
                    "Firecrawl 返回了不允许跟随的重定向响应。");
            }

            JsonDocument document;
            try
            {
                await using var stream = await response.Content.ReadAsStreamAsync(timeoutSource.Token);
                document = await JsonDocument.ParseAsync(stream, cancellationToken: timeoutSource.Token);
            }
            catch (JsonException exception)
            {
                throw new ApiException(
                    StatusCodes.Status502BadGateway,
                    ApiErrorCodes.UpstreamInvalidResponse,
                    "Firecrawl 返回了无法解析的非 JSON 响应。",
                    null,
                    exception);
            }

            if (!response.IsSuccessStatusCode)
            {
                using (document)
                {
                    throw CreateHttpFailure(response.StatusCode, document.RootElement, operation);
                }
            }

            return document;
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ApiException(
                StatusCodes.Status504GatewayTimeout,
                ApiErrorCodes.RequestTimeout,
                "等待 Firecrawl 响应超时。",
                null,
                exception);
        }
        catch (HttpRequestException exception)
        {
            throw new ApiException(
                StatusCodes.Status503ServiceUnavailable,
                ApiErrorCodes.FirecrawlUnavailable,
                "Firecrawl 未启动或无法连接。",
                null,
                exception);
        }
    }

    private async Task<CrawlStatusResult> AggregateCompletedCrawlAsync(
        string id,
        CrawlStatusResult firstPage,
        CancellationToken cancellationToken)
    {
        var pages = firstPage.Pages.Take(MaxCrawlDocuments).ToList();
        var next = firstPage.Next;
        var visited = new HashSet<string>(StringComparer.Ordinal);

        while (!string.IsNullOrWhiteSpace(next) && pages.Count < MaxCrawlDocuments)
        {
            var validatedNext = ValidateCrawlNextUri(next, id, pages.Count);
            if (!visited.Add(validatedNext.Uri.AbsoluteUri))
            {
                throw InvalidPagination("Firecrawl crawl 分页返回了重复的 next URL。");
            }

            using var response = await SendJsonAsync(
                HttpMethod.Get,
                validatedNext.Uri.AbsoluteUri,
                null,
                options.RequestTimeout,
                FirecrawlOperation.GetCrawlStatus,
                cancellationToken);

            var page = FirecrawlResponseParser.ParseCrawlStatus(response.RootElement, id);
            if (page.Status != "completed")
            {
                throw InvalidPagination("已完成 Crawl 的后续分页返回了不一致的状态。");
            }

            var remaining = MaxCrawlDocuments - pages.Count;
            pages.AddRange(page.Pages.Take(remaining));
            next = page.Next;
        }

        return firstPage with
        {
            Total = Math.Max(firstPage.Total, pages.Count),
            Completed = Math.Max(firstPage.Completed, pages.Count),
            Next = null,
            Pages = pages,
        };
    }

    private ValidatedNextUri ValidateCrawlNextUri(string rawNext, string id, int expectedSkip)
    {
        if (!Uri.TryCreate(options.BaseUri, rawNext, out var nextUri) ||
            !nextUri.IsAbsoluteUri ||
            !string.IsNullOrEmpty(nextUri.UserInfo) ||
            !string.IsNullOrEmpty(nextUri.Fragment))
        {
            throw InvalidPagination("Firecrawl crawl 分页返回了无效的 next URL。");
        }

        var expectedUri = new Uri(options.BaseUri, $"v2/crawl/{Uri.EscapeDataString(id)}");
        if (!string.Equals(nextUri.Scheme, expectedUri.Scheme, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(nextUri.IdnHost, expectedUri.IdnHost, StringComparison.OrdinalIgnoreCase) ||
            nextUri.Port != expectedUri.Port ||
            !string.Equals(nextUri.AbsolutePath, expectedUri.AbsolutePath, StringComparison.Ordinal))
        {
            throw InvalidPagination("Firecrawl crawl 分页 next URL 不属于当前任务或当前 Firecrawl 实例。");
        }

        Dictionary<string, string> parameters;
        try
        {
            parameters = ParsePaginationQuery(nextUri.Query);
        }
        catch (UriFormatException exception)
        {
            throw new ApiException(
                StatusCodes.Status502BadGateway,
                ApiErrorCodes.UpstreamInvalidResponse,
                "Firecrawl crawl 分页查询参数编码无效。",
                null,
                exception);
        }
        if (!parameters.TryGetValue("skip", out var rawSkip) ||
            !int.TryParse(rawSkip, out var skip) ||
            skip != expectedSkip ||
            skip < 0 ||
            skip > MaxCrawlDocuments)
        {
            throw InvalidPagination("Firecrawl crawl 分页 skip 游标不连续或超出范围。");
        }

        if (parameters.TryGetValue("limit", out var rawLimit) &&
            (!int.TryParse(rawLimit, out var limit) || limit is < 1 or > MaxCrawlDocuments))
        {
            throw InvalidPagination("Firecrawl crawl 分页 limit 超出范围。");
        }

        return new ValidatedNextUri(nextUri);
    }

    private static Dictionary<string, string> ParsePaginationQuery(string query)
    {
        var parameters = new Dictionary<string, string>(StringComparer.Ordinal);
        var trimmed = query.TrimStart('?');
        if (string.IsNullOrEmpty(trimmed))
        {
            return parameters;
        }

        foreach (var component in trimmed.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = component.Split('=', 2);
            var key = Uri.UnescapeDataString(pair[0]);
            var value = pair.Length == 2 ? Uri.UnescapeDataString(pair[1]) : string.Empty;

            if ((key != "skip" && key != "limit") || !parameters.TryAdd(key, value))
            {
                throw InvalidPagination("Firecrawl crawl 分页查询参数无效。");
            }
        }

        return parameters;
    }

    private static ApiException CreateHttpFailure(
        HttpStatusCode statusCode,
        JsonElement root,
        FirecrawlOperation operation)
    {
        var upstreamMessage = FirecrawlResponseParser.GetSafeUpstreamMessage(root);
        var status = (int)statusCode;

        if (operation == FirecrawlOperation.GetCrawlStatus && statusCode == HttpStatusCode.NotFound)
        {
            return new ApiException(
                StatusCodes.Status404NotFound,
                ApiErrorCodes.CrawlNotFound,
                "未找到该 Crawl 任务。");
        }

        if (statusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.GatewayTimeout)
        {
            return new ApiException(
                StatusCodes.Status504GatewayTimeout,
                ApiErrorCodes.RequestTimeout,
                Append("Firecrawl 请求超时。", upstreamMessage));
        }

        if (statusCode is HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable)
        {
            return new ApiException(
                StatusCodes.Status503ServiceUnavailable,
                ApiErrorCodes.FirecrawlUnavailable,
                Append("Firecrawl 当前不可用。", upstreamMessage));
        }

        if (status is >= 400 and < 500)
        {
            return new ApiException(
                StatusCodes.Status502BadGateway,
                ApiErrorCodes.FirecrawlRejected,
                Append("Firecrawl 拒绝了请求。", upstreamMessage));
        }

        return new ApiException(
            StatusCodes.Status502BadGateway,
            ApiErrorCodes.TargetFetchFailed,
            Append("Firecrawl 未能完成目标网页请求。", upstreamMessage));
    }

    private static TimeSpan Min(TimeSpan left, TimeSpan right) => left <= right ? left : right;

    private static bool IsRedirect(HttpStatusCode statusCode)
    {
        var status = (int)statusCode;
        return status is >= 300 and <= 399;
    }

    private static string Append(string message, string? upstreamMessage)
    {
        return upstreamMessage is null ? message : $"{message} {upstreamMessage}";
    }

    private static ApiException InvalidPagination(string message)
    {
        return new ApiException(
            StatusCodes.Status502BadGateway,
            ApiErrorCodes.UpstreamInvalidResponse,
            message);
    }

    private sealed record ValidatedNextUri(Uri Uri);
}
