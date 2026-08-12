namespace CrawlerConsole.Api.Errors;

public class ApiException : Exception
{
    public ApiException(int statusCode, string code, string message, object? details = null, Exception? innerException = null)
        : base(message, innerException)
    {
        StatusCode = statusCode;
        Code = code;
        Details = details;
    }

    public int StatusCode { get; }

    public string Code { get; }

    public object? Details { get; }

    public static ApiException Validation(string field, string message)
    {
        return new ApiException(
            StatusCodes.Status400BadRequest,
            ApiErrorCodes.ValidationError,
            "请求参数不符合要求。",
            new Dictionary<string, string[]> { [field] = [message] });
    }
}
