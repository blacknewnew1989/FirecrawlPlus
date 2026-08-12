using CrawlerConsole.Api.Configuration;
using Microsoft.Extensions.Configuration;

namespace CrawlerConsole.Api.Tests;

public sealed class BackendOptionsTests
{
    [Fact]
    public void PrivateNetworkOverride_IsRejectedAtStartup()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ALLOW_PRIVATE_NETWORK"] = "true",
            })
            .Build();

        var exception = Assert.Throws<InvalidOperationException>(
            () => BackendOptions.FromConfiguration(configuration));

        Assert.Contains("must remain false", exception.Message, StringComparison.Ordinal);
    }
}
