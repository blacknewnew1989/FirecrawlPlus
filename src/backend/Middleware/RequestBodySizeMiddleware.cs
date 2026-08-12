using CrawlerConsole.Api.Configuration;
using CrawlerConsole.Api.Errors;

namespace CrawlerConsole.Api.Middleware;

public sealed class RequestBodySizeMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, BackendOptions options)
    {
        if (context.Request.ContentLength is > 0 &&
            context.Request.ContentLength > options.MaxRequestBodyBytes)
        {
            await ApiErrorWriter.WriteAsync(
                context,
                StatusCodes.Status413PayloadTooLarge,
                ApiErrorCodes.ValidationError,
                "请求体过大。",
                null,
                context.RequestAborted);
            return;
        }

        await next(context);
    }
}
