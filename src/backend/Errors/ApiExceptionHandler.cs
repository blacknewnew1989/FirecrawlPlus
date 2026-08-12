using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;

namespace CrawlerConsole.Api.Errors;

public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (httpContext.Response.HasStarted)
        {
            return false;
        }

        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            return false;
        }

        int statusCode;
        string code;
        string message;
        object? details;

        switch (exception)
        {
            case ApiException apiException:
                statusCode = apiException.StatusCode;
                code = apiException.Code;
                message = apiException.Message;
                details = apiException.Details;
                logger.LogWarning(
                    "Request failed with {ErrorCode}; traceId={TraceId}",
                    code,
                    httpContext.TraceIdentifier);
                break;

            case BadHttpRequestException badRequestException:
                statusCode = badRequestException.StatusCode switch
                {
                    StatusCodes.Status413PayloadTooLarge => StatusCodes.Status413PayloadTooLarge,
                    StatusCodes.Status415UnsupportedMediaType => StatusCodes.Status415UnsupportedMediaType,
                    _ => StatusCodes.Status400BadRequest,
                };
                code = statusCode == StatusCodes.Status415UnsupportedMediaType
                    ? ApiErrorCodes.UnsupportedMediaType
                    : ApiErrorCodes.ValidationError;
                message = statusCode switch
                {
                    StatusCodes.Status413PayloadTooLarge => "请求体过大。",
                    StatusCodes.Status415UnsupportedMediaType =>
                        "请求 Content-Type 不受支持，请使用 application/json。",
                    _ => "请求体不是有效的 JSON，或字段类型不正确。",
                };
                details = null;
                break;

            case JsonException:
                statusCode = StatusCodes.Status400BadRequest;
                code = ApiErrorCodes.ValidationError;
                message = "请求体不是有效的 JSON，或包含未支持的字段。";
                details = null;
                break;

            default:
                statusCode = StatusCodes.Status500InternalServerError;
                code = ApiErrorCodes.InternalError;
                message = "服务处理请求时发生未预期错误。";
                details = null;
                logger.LogError(
                    exception,
                    "Unhandled request error; traceId={TraceId}",
                    httpContext.TraceIdentifier);
                break;
        }

        await ApiErrorWriter.WriteAsync(
            httpContext,
            statusCode,
            code,
            message,
            details,
            cancellationToken);

        return true;
    }
}
