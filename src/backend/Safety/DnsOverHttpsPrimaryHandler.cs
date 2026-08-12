namespace CrawlerConsole.Api.Safety;

internal static class DnsOverHttpsPrimaryHandler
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
