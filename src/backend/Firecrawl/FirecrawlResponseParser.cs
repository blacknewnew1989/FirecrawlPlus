using System.Text.Json;
using System.Text.RegularExpressions;
using CrawlerConsole.Api.Contracts;
using CrawlerConsole.Api.Errors;

namespace CrawlerConsole.Api.Firecrawl;

internal static partial class FirecrawlResponseParser
{
    public static PageDocument ParseScrape(JsonElement root, string fallbackUrl)
    {
        EnsureSuccessfulObject(root, FirecrawlOperation.Scrape);

        if (!TryGetProperty(root, out var data, "data") || data.ValueKind != JsonValueKind.Object)
        {
            throw InvalidResponse("Firecrawl scrape 响应缺少 data 对象。");
        }

        return ParsePageDocument(data, fallbackUrl);
    }

    public static MapResult ParseMap(JsonElement root)
    {
        EnsureSuccessfulObject(root, FirecrawlOperation.Map);

        JsonElement links;
        if (!TryGetProperty(root, out links, "links"))
        {
            if (!TryGetProperty(root, out var data, "data") ||
                data.ValueKind != JsonValueKind.Object ||
                !TryGetProperty(data, out links, "links"))
            {
                links = default;
            }
        }

        if (links.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return new MapResult([], 0);
        }

        if (links.ValueKind != JsonValueKind.Array)
        {
            throw InvalidResponse("Firecrawl map 响应中的 links 不是数组。");
        }

        var normalizedLinks = new List<MapLink>();
        foreach (var item in links.EnumerateArray())
        {
            switch (item.ValueKind)
            {
                case JsonValueKind.String:
                    {
                        var url = item.GetString();
                        if (!string.IsNullOrWhiteSpace(url))
                        {
                            normalizedLinks.Add(new MapLink(url, null, null));
                        }

                        break;
                    }
                case JsonValueKind.Object:
                    {
                        var url = ReadString(item, "url", "sourceURL", "sourceUrl");
                        if (!string.IsNullOrWhiteSpace(url))
                        {
                            normalizedLinks.Add(new MapLink(
                                url,
                                ReadString(item, "title"),
                                ReadString(item, "description")));
                        }

                        break;
                    }
            }
        }

        return new MapResult(normalizedLinks, normalizedLinks.Count);
    }

    public static CrawlStartResult ParseCrawlStart(JsonElement root)
    {
        EnsureSuccessfulObject(root, FirecrawlOperation.StartCrawl);

        var id = ReadString(root, "id");
        if (string.IsNullOrWhiteSpace(id) || !CrawlIdRegex().IsMatch(id))
        {
            throw InvalidResponse("Firecrawl crawl 响应缺少有效的任务 ID。");
        }

        return new CrawlStartResult(id, $"/api/crawls/{id}");
    }

    public static CrawlStatusResult ParseCrawlStatus(JsonElement root, string id)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw InvalidResponse("Firecrawl crawl 状态响应不是 JSON 对象。");
        }

        var rawStatus = ReadString(root, "status");
        var status = NormalizeStatus(rawStatus);
        var success = ReadBoolean(root, "success");

        if (status == "failed")
        {
            return new CrawlStatusResult(
                id,
                status,
                ReadNonNegativeInt(root, "total"),
                ReadNonNegativeInt(root, "completed"),
                ReadString(root, "next"),
                GetSafeUpstreamMessage(root) ?? "Crawl 任务失败。",
                ParsePages(root));
        }

        if (success == false)
        {
            ThrowLogicalFailure(root, FirecrawlOperation.GetCrawlStatus);
        }

        if (status is null)
        {
            throw InvalidResponse("Firecrawl crawl 状态响应缺少有效的 status。");
        }

        return new CrawlStatusResult(
            id,
            status,
            ReadNonNegativeInt(root, "total"),
            ReadNonNegativeInt(root, "completed"),
            ReadString(root, "next"),
            null,
            ParsePages(root));
    }

    public static string? GetSafeUpstreamMessage(JsonElement root)
    {
        var raw = ReadString(root, "error", "message");
        if (raw is null &&
            TryGetProperty(root, out var errorObject, "error") &&
            errorObject.ValueKind == JsonValueKind.Object)
        {
            raw = ReadString(errorObject, "message", "error");
        }

        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var firstLine = raw.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
        if (string.IsNullOrWhiteSpace(firstLine))
        {
            return null;
        }

        return firstLine.Length <= 300 ? firstLine : firstLine[..300] + "…";
    }

    public static void ThrowLogicalFailure(JsonElement root, FirecrawlOperation operation)
    {
        var upstreamMessage = GetSafeUpstreamMessage(root);
        var upstreamCode = ReadString(root, "code");
        var combined = $"{upstreamCode} {upstreamMessage}";

        if (combined.Contains("timeout", StringComparison.OrdinalIgnoreCase))
        {
            throw new ApiException(
                StatusCodes.Status504GatewayTimeout,
                ApiErrorCodes.RequestTimeout,
                AppendUpstreamMessage("Firecrawl 请求超时。", upstreamMessage));
        }

        if (operation == FirecrawlOperation.GetCrawlStatus &&
            combined.Contains("not found", StringComparison.OrdinalIgnoreCase))
        {
            throw new ApiException(
                StatusCodes.Status404NotFound,
                ApiErrorCodes.CrawlNotFound,
                "未找到该 Crawl 任务。");
        }

        if (operation == FirecrawlOperation.StartCrawl)
        {
            throw new ApiException(
                StatusCodes.Status502BadGateway,
                ApiErrorCodes.FirecrawlRejected,
                AppendUpstreamMessage("Firecrawl 拒绝创建 Crawl 任务。", upstreamMessage));
        }

        throw new ApiException(
            StatusCodes.Status502BadGateway,
            ApiErrorCodes.TargetFetchFailed,
            AppendUpstreamMessage("Firecrawl 未能完成目标网页请求。", upstreamMessage));
    }

    private static IReadOnlyList<PageDocument> ParsePages(JsonElement root)
    {
        JsonElement data;
        if (!TryGetProperty(root, out data, "data", "pages") || data.ValueKind == JsonValueKind.Null)
        {
            return [];
        }

        if (data.ValueKind != JsonValueKind.Array)
        {
            throw InvalidResponse("Firecrawl crawl 状态响应中的 data 不是数组。");
        }

        var pages = new List<PageDocument>();
        foreach (var item in data.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Object)
            {
                pages.Add(ParsePageDocument(item, string.Empty));
            }
        }

        return pages;
    }

    private static PageDocument ParsePageDocument(JsonElement document, string fallbackUrl)
    {
        var metadata = TryGetProperty(document, out var metadataElement, "metadata") &&
                       metadataElement.ValueKind == JsonValueKind.Object
            ? metadataElement
            : default;

        var sourceUrl = metadata.ValueKind == JsonValueKind.Object
            ? ReadString(metadata, "sourceURL", "sourceUrl", "url")
            : null;
        sourceUrl ??= ReadString(document, "sourceURL", "sourceUrl", "url");
        sourceUrl ??= fallbackUrl;

        return new PageDocument(
            ReadString(document, "markdown"),
            ReadString(document, "html"),
            ReadStringArray(document, "links"),
            new PageMetadata(
                metadata.ValueKind == JsonValueKind.Object ? ReadString(metadata, "title") : null,
                metadata.ValueKind == JsonValueKind.Object ? ReadString(metadata, "description") : null,
                sourceUrl,
                metadata.ValueKind == JsonValueKind.Object ? ReadNullableInt(metadata, "statusCode") : null,
                metadata.ValueKind == JsonValueKind.Object ? ReadString(metadata, "language") : null));
    }

    private static void EnsureSuccessfulObject(JsonElement root, FirecrawlOperation operation)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw InvalidResponse("Firecrawl 响应不是 JSON 对象。");
        }

        var success = ReadBoolean(root, "success");
        if (success == false)
        {
            ThrowLogicalFailure(root, operation);
        }

        if (success != true)
        {
            throw InvalidResponse("Firecrawl 响应缺少 success=true。");
        }
    }

    private static string? NormalizeStatus(string? status)
    {
        return status?.ToLowerInvariant() switch
        {
            "queued" or "pending" or "waiting" => "queued",
            "scraping" or "processing" or "active" => "scraping",
            "completed" or "complete" => "completed",
            "failed" => "failed",
            "cancelled" or "canceled" => "cancelled",
            _ => null,
        };
    }

    private static IReadOnlyList<string> ReadStringArray(JsonElement element, params string[] names)
    {
        if (!TryGetProperty(element, out var value, names) || value.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return value.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.String)
            .Select(item => item.GetString())
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Cast<string>()
            .ToArray();
    }

    private static string? ReadString(JsonElement element, params string[] names)
    {
        if (!TryGetProperty(element, out var value, names))
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    private static bool? ReadBoolean(JsonElement element, params string[] names)
    {
        if (!TryGetProperty(element, out var value, names))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null,
        };
    }

    private static int ReadNonNegativeInt(JsonElement element, params string[] names)
    {
        return Math.Max(0, ReadNullableInt(element, names) ?? 0);
    }

    private static int? ReadNullableInt(JsonElement element, params string[] names)
    {
        if (!TryGetProperty(element, out var value, names))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
        {
            return number;
        }

        return value.ValueKind == JsonValueKind.String && int.TryParse(value.GetString(), out number)
            ? number
            : null;
    }

    private static bool TryGetProperty(JsonElement element, out JsonElement value, params string[] names)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var name in names)
            {
                if (element.TryGetProperty(name, out value))
                {
                    return true;
                }
            }
        }

        value = default;
        return false;
    }

    private static ApiException InvalidResponse(string message)
    {
        return new ApiException(
            StatusCodes.Status502BadGateway,
            ApiErrorCodes.UpstreamInvalidResponse,
            message);
    }

    private static string AppendUpstreamMessage(string message, string? upstreamMessage)
    {
        return upstreamMessage is null ? message : $"{message} {upstreamMessage}";
    }

    [GeneratedRegex("^[A-Za-z0-9_-]{1,128}$", RegexOptions.CultureInvariant)]
    private static partial Regex CrawlIdRegex();
}
