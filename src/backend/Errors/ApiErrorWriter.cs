namespace CrawlerConsole.Api.Errors;

public sealed record ApiError(string Code, string Message, object? Details, string TraceId);

public sealed record ErrorResponse(bool Success, ApiError Error);

public static class ApiErrorWriter
{
    public static Task WriteAsync(
        HttpContext context,
        int statusCode,
        string code,
        string message,
        object? details,
        CancellationToken cancellationToken = default)
    {
        context.Response.StatusCode = statusCode;
        var response = new ErrorResponse(
            false,
            new ApiError(code, message, details, GetTraceId(context)));

        return context.Response.WriteAsJsonAsync(response, cancellationToken);
    }

    private static string GetTraceId(HttpContext context)
    {
        // RequestLoggingMiddleware and ApiExceptionHandler log this same value.
        return context.TraceIdentifier;
    }
}
