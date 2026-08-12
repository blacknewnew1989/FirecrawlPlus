using CrawlerConsole.Api.Firecrawl;
using CrawlerConsole.Api.Safety;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrawlerConsole.Api.Tests;

internal sealed class ApiApplicationFactory : WebApplicationFactory<Program>
{
    public FakeFirecrawlClient Firecrawl { get; } = new();

    public IFirecrawlClient? FirecrawlOverride { get; set; }

    public IDnsResolver DnsResolver { get; set; } = new FakeDnsResolver();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IFirecrawlClient>();
            services.AddSingleton<IFirecrawlClient>(FirecrawlOverride ?? Firecrawl);

            services.RemoveAll<IDnsResolver>();
            services.AddSingleton(DnsResolver);
        });
    }
}
