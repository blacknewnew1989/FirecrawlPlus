using System.Text.Json;
using CrawlerConsole.Api.Errors;

namespace CrawlerConsole.Api.Tests;

public sealed class ApiErrorWriterTests
{
    [Fact]
    public async Task ErrorTraceId_MatchesTheHttpContextIdentifierUsedByRequestLogs()
    {
        var context = new DefaultHttpContext
        {
            TraceIdentifier = "request-trace-123",
        };
        context.Response.Body = new MemoryStream();

        await ApiErrorWriter.WriteAsync(
            context,
            StatusCodes.Status400BadRequest,
            ApiErrorCodes.ValidationError,
            "请求参数有误。",
            null);

        context.Response.Body.Position = 0;
        using var json = await JsonDocument.ParseAsync(context.Response.Body);

        Assert.Equal(
            context.TraceIdentifier,
            json.RootElement.GetProperty("error").GetProperty("traceId").GetString());
    }
}
