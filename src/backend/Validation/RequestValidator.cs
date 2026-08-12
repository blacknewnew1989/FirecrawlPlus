using System.Text.RegularExpressions;
using CrawlerConsole.Api.Configuration;
using CrawlerConsole.Api.Contracts;
using CrawlerConsole.Api.Errors;

namespace CrawlerConsole.Api.Validation;

public static partial class RequestValidator
{
    private const int MaxMapSearchLength = 200;
    private const int MaxMapLimit = 5_000;
    private const int MaxPathRules = 20;
    private const int MaxPathRuleLength = 200;
    private const int MinScrapeTimeoutMs = 5_000;
    private const int MaxScrapeTimeoutMs = 60_000;
    private const long MaxScrapeAgeMs = 604_800_000;

    private static readonly HashSet<string> AllowedFormats =
        new(StringComparer.Ordinal) { "markdown", "html", "links" };

    private static readonly Regex CrawlIdPattern =
        new("^[A-Za-z0-9_-]{1,128}$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    public static ScrapeInput Validate(ScrapeRequest? request)
    {
        if (request is null)
        {
            throw ApiException.Validation("body", "请求体不能为空。");
        }

        if (request.Formats is null || request.Formats.Count is < 1 or > 3)
        {
            throw ApiException.Validation("formats", "formats 必须包含 1 到 3 个值。");
        }

        if (request.Formats.Any(format => !AllowedFormats.Contains(format)))
        {
            throw ApiException.Validation("formats", "formats 仅支持 markdown、html 和 links。");
        }

        if (request.Formats.Distinct(StringComparer.Ordinal).Count() != request.Formats.Count)
        {
            throw ApiException.Validation("formats", "formats 不能包含重复值。");
        }

        if (request.TimeoutMs is < MinScrapeTimeoutMs or > MaxScrapeTimeoutMs)
        {
            throw ApiException.Validation(
                "timeoutMs",
                $"timeoutMs 必须在 {MinScrapeTimeoutMs} 到 {MaxScrapeTimeoutMs} 之间。");
        }

        if (request.MaxAgeMs is < 0 or > MaxScrapeAgeMs)
        {
            throw ApiException.Validation(
                "maxAgeMs",
                $"maxAgeMs 必须在 0 到 {MaxScrapeAgeMs} 之间。");
        }

        return new ScrapeInput(
            request.Url ?? string.Empty,
            request.Formats.ToArray(),
            request.OnlyMainContent,
            request.TimeoutMs,
            request.MaxAgeMs);
    }

    public static MapInput Validate(MapRequest? request)
    {
        if (request is null)
        {
            throw ApiException.Validation("body", "请求体不能为空。");
        }

        if (request.Search?.Length > MaxMapSearchLength)
        {
            throw ApiException.Validation("search", $"search 长度不能超过 {MaxMapSearchLength} 个字符。");
        }

        if (request.Limit is < 1 or > MaxMapLimit)
        {
            throw ApiException.Validation("limit", $"limit 必须在 1 到 {MaxMapLimit} 之间。");
        }

        return new MapInput(request.Url ?? string.Empty, request.Search, request.Limit);
    }

    public static CrawlStartInput Validate(CrawlStartRequest? request, BackendOptions options)
    {
        if (request is null)
        {
            throw ApiException.Validation("body", "请求体不能为空。");
        }

        if (request.Limit is < 1 || request.Limit > options.MaxCrawlPages)
        {
            throw ApiException.Validation("limit", $"limit 必须在 1 到 {options.MaxCrawlPages} 之间。");
        }

        if (request.MaxDiscoveryDepth is < 0 || request.MaxDiscoveryDepth > options.MaxCrawlDepth)
        {
            throw ApiException.Validation(
                "maxDiscoveryDepth",
                $"maxDiscoveryDepth 必须在 0 到 {options.MaxCrawlDepth} 之间。");
        }

        if (request.MaxConcurrency is < 1 || request.MaxConcurrency > options.MaxCrawlConcurrency)
        {
            throw ApiException.Validation(
                "maxConcurrency",
                $"maxConcurrency 必须在 1 到 {options.MaxCrawlConcurrency} 之间。");
        }

        ValidatePathRules(request.IncludePaths, "includePaths");
        ValidatePathRules(request.ExcludePaths, "excludePaths");

        return new CrawlStartInput(
            request.Url ?? string.Empty,
            request.Limit,
            request.MaxDiscoveryDepth,
            request.MaxConcurrency,
            request.IncludePaths!.ToArray(),
            request.ExcludePaths!.ToArray(),
            request.OnlyMainContent);
    }

    public static string ValidateCrawlId(string? id)
    {
        if (string.IsNullOrWhiteSpace(id) || !CrawlIdPattern.IsMatch(id))
        {
            throw ApiException.Validation(
                "id",
                "Crawl ID 只能包含字母、数字、连字符和下划线，且长度不能超过 128 个字符。");
        }

        return id;
    }

    private static void ValidatePathRules(IReadOnlyList<string>? rules, string field)
    {
        if (rules is null)
        {
            throw ApiException.Validation(field, $"{field} 不能为 null。");
        }

        if (rules.Count > MaxPathRules)
        {
            throw ApiException.Validation(field, $"{field} 最多包含 {MaxPathRules} 条规则。");
        }

        if (rules.Any(rule => rule is null || rule.Length > MaxPathRuleLength))
        {
            throw ApiException.Validation(field, $"{field} 每条规则长度不能超过 {MaxPathRuleLength} 个字符。");
        }
    }
}
