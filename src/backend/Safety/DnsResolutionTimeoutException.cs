namespace CrawlerConsole.Api.Safety;

internal sealed class DnsResolutionTimeoutException(Exception innerException)
    : Exception("The DNS safety resolution deadline elapsed.", innerException);
