using System.Text.Json;
using System.Text.Json.Serialization;
using CrawlerConsole.Api.Configuration;
using CrawlerConsole.Api.Endpoints;
using CrawlerConsole.Api.Errors;
using CrawlerConsole.Api.Firecrawl;
using CrawlerConsole.Api.Middleware;
using CrawlerConsole.Api.Safety;

var builder = WebApplication.CreateBuilder(args);

var backendOptions = BackendOptions.FromConfiguration(builder.Configuration);
var firecrawlOptions = FirecrawlOptions.FromConfiguration(builder.Configuration);
var dnsResolverOptions = DnsResolverOptions.FromConfiguration(builder.Configuration);

builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = backendOptions.MaxRequestBodyBytes;
});

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.SerializerOptions.DictionaryKeyPolicy = JsonNamingPolicy.CamelCase;
    options.SerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
});
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);

builder.Services.AddSingleton(backendOptions);
builder.Services.AddSingleton(firecrawlOptions);
builder.Services.AddSingleton(dnsResolverOptions);
builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
builder.Services.AddSingleton<ISystemDnsResolver, SystemDnsResolver>();
builder.Services.AddSingleton<UrlSafetyValidator>();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddProblemDetails();

builder.Services
    .AddHttpClient<IDnsResolver, ProxyAwareDnsResolver>((serviceProvider, client) =>
    {
        var options = serviceProvider.GetRequiredService<DnsResolverOptions>();
        client.BaseAddress = options.BaseUri;
        client.Timeout = Timeout.InfiniteTimeSpan;
        client.MaxResponseContentBufferSize = DnsResolverOptions.MaxResponseBytes;
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    })
    .ConfigurePrimaryHttpMessageHandler(DnsOverHttpsPrimaryHandler.Create)
    .RemoveAllLoggers()
    .SetHandlerLifetime(TimeSpan.FromMinutes(5));

builder.Services
    .AddHttpClient<IFirecrawlClient, FirecrawlClient>((serviceProvider, client) =>
    {
        var options = serviceProvider.GetRequiredService<FirecrawlOptions>();
        client.BaseAddress = options.BaseUri;
        client.Timeout = Timeout.InfiniteTimeSpan;
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    })
    .ConfigurePrimaryHttpMessageHandler(FirecrawlPrimaryHandler.Create)
    .RemoveAllLoggers()
    .SetHandlerLifetime(TimeSpan.FromMinutes(5));

var app = builder.Build();

app.UseMiddleware<RequestLoggingMiddleware>();
app.UseExceptionHandler();
app.UseMiddleware<RequestBodySizeMiddleware>();
app.UseStatusCodePages(async statusCodeContext =>
{
    var context = statusCodeContext.HttpContext;
    if (!context.Request.Path.StartsWithSegments("/api"))
    {
        return;
    }

    var error = context.Response.StatusCode switch
    {
        StatusCodes.Status404NotFound => (
            ApiErrorCodes.NotFound,
            "未找到请求的 API 路由。"),
        StatusCodes.Status405MethodNotAllowed => (
            ApiErrorCodes.MethodNotAllowed,
            "该 API 路由不支持当前请求方法。"),
        StatusCodes.Status415UnsupportedMediaType => (
            ApiErrorCodes.UnsupportedMediaType,
            "请求 Content-Type 不受支持，请使用 application/json。"),
        _ => default,
    };

    if (error != default)
    {
        await ApiErrorWriter.WriteAsync(
            context,
            context.Response.StatusCode,
            error.Item1,
            error.Item2,
            null,
            context.RequestAborted);
    }
});

app.MapHealthEndpoints();
app.MapScrapeEndpoints();
app.MapMapEndpoints();
app.MapCrawlEndpoints();

app.Run();

public partial class Program;
