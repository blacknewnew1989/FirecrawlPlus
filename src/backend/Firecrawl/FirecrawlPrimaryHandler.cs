namespace CrawlerConsole.Api.Firecrawl;

internal static class FirecrawlPrimaryHandler
{
    public static SocketsHttpHandler Create()
    {
        return new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            PreAuthenticate = false,
            Credentials = null,
            DefaultProxyCredentials = null,
        };
    }
}
