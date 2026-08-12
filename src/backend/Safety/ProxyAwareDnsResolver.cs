using System.Net;
using System.Text.Json;

namespace CrawlerConsole.Api.Safety;

public sealed class ProxyAwareDnsResolver(
    HttpClient httpClient,
    ISystemDnsResolver systemDnsResolver,
    DnsResolverOptions options,
    ILogger<ProxyAwareDnsResolver> logger) : IDnsResolver
{
    public async Task<IPAddress[]> ResolveAsync(string host, CancellationToken cancellationToken)
    {
        if (IPAddress.TryParse(host.Trim('[', ']'), out var literalAddress))
        {
            return [literalAddress];
        }

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(options.Timeout);

        try
        {
            return await ResolveWithinDeadlineAsync(host, timeoutSource.Token);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException exception)
        {
            throw new DnsResolutionTimeoutException(exception);
        }
    }

    private async Task<IPAddress[]> ResolveWithinDeadlineAsync(
        string host,
        CancellationToken deadlineToken)
    {
        var systemAddresses = await systemDnsResolver
            .ResolveAsync(host, deadlineToken)
            .WaitAsync(deadlineToken);
        deadlineToken.ThrowIfCancellationRequested();

        var hasOnlySyntheticAddresses = systemAddresses.Length > 0 &&
            systemAddresses.All(IpAddressRules.IsSyntheticDnsAddress);
        deadlineToken.ThrowIfCancellationRequested();
        if (!hasOnlySyntheticAddresses)
        {
            return systemAddresses;
        }

        logger.LogInformation(
            "System DNS returned only synthetic benchmarking addresses; validating the hostname with DNS-over-HTTPS");

        try
        {
            var ipv4Task = QueryAsync(host, "A", 1, deadlineToken);
            var ipv6Task = QueryAsync(host, "AAAA", 28, deadlineToken);
            var queryResults = await Task.WhenAll(ipv4Task, ipv6Task).WaitAsync(deadlineToken);
            var verifiedAddresses = queryResults
                .SelectMany(addresses => addresses)
                .Distinct()
                .ToArray();
            deadlineToken.ThrowIfCancellationRequested();

            return verifiedAddresses.Length == 0 ? systemAddresses : verifiedAddresses;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            deadlineToken.ThrowIfCancellationRequested();
            logger.LogWarning(
                "DNS-over-HTTPS verification failed with {ExceptionType}; retaining the blocked synthetic DNS answer",
                exception.GetType().Name);
            return systemAddresses;
        }
    }

    private async Task<IReadOnlyList<IPAddress>> QueryAsync(
        string host,
        string recordType,
        int numericRecordType,
        CancellationToken cancellationToken)
    {
        var path = $"resolve?name={Uri.EscapeDataString(host)}&type={recordType}&cd=false";
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        using var response = await httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                "DNS-over-HTTPS returned a non-success status.",
                null,
                response.StatusCode);
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var readBuffer = new byte[8 * 1024];
        while (true)
        {
            var bytesRead = await stream.ReadAsync(readBuffer, cancellationToken);
            if (bytesRead == 0)
            {
                break;
            }

            if (buffer.Length + bytesRead > DnsResolverOptions.MaxResponseBytes)
            {
                throw new HttpRequestException("DNS-over-HTTPS response exceeded the configured size limit.");
            }

            buffer.Write(readBuffer, 0, bytesRead);
        }

        buffer.Position = 0;
        using var document = await JsonDocument.ParseAsync(buffer, cancellationToken: cancellationToken);
        var root = document.RootElement;
        if (!root.TryGetProperty("Status", out var status) ||
            status.ValueKind != JsonValueKind.Number ||
            !status.TryGetInt32(out var statusCode) ||
            statusCode != 0)
        {
            throw new JsonException("DNS-over-HTTPS returned an invalid or unsuccessful DNS status.");
        }

        if (!root.TryGetProperty("Answer", out var answers) || answers.ValueKind == JsonValueKind.Null)
        {
            return [];
        }

        if (answers.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("DNS-over-HTTPS returned a malformed answer collection.");
        }

        var addresses = new List<IPAddress>();
        foreach (var answer in answers.EnumerateArray())
        {
            if (answer.ValueKind != JsonValueKind.Object ||
                !answer.TryGetProperty("type", out var type) ||
                !type.TryGetInt32(out var answerType))
            {
                throw new JsonException("DNS-over-HTTPS returned a malformed answer.");
            }

            if (answerType != numericRecordType)
            {
                continue;
            }

            if (!answer.TryGetProperty("data", out var data) ||
                data.ValueKind != JsonValueKind.String ||
                !IPAddress.TryParse(data.GetString(), out var address) ||
                (numericRecordType == 1 && address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) ||
                (numericRecordType == 28 && address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetworkV6))
            {
                throw new JsonException("DNS-over-HTTPS returned a malformed address answer.");
            }

            addresses.Add(address);
        }

        return addresses;
    }
}
