namespace CrawlerConsole.Api.Errors;

public static class ApiErrorCodes
{
    public const string ValidationError = "VALIDATION_ERROR";
    public const string InvalidUrl = "INVALID_URL";
    public const string UrlNotAllowed = "URL_NOT_ALLOWED";
    public const string FirecrawlUnavailable = "FIRECRAWL_UNAVAILABLE";
    public const string FirecrawlRejected = "FIRECRAWL_REJECTED";
    public const string TargetFetchFailed = "TARGET_FETCH_FAILED";
    public const string RequestTimeout = "REQUEST_TIMEOUT";
    public const string CrawlNotFound = "CRAWL_NOT_FOUND";
    public const string UpstreamInvalidResponse = "UPSTREAM_INVALID_RESPONSE";
    public const string NotFound = "NOT_FOUND";
    public const string MethodNotAllowed = "METHOD_NOT_ALLOWED";
    public const string UnsupportedMediaType = "UNSUPPORTED_MEDIA_TYPE";
    public const string BackendUnavailable = "BACKEND_UNAVAILABLE";
    public const string InternalError = "INTERNAL_ERROR";
}
