using System.Net;
using EnterpriseKnowledgePlatform.Connectors.Website;

namespace EnterpriseKnowledgePlatform.Tests;

public class WebsiteConnectorSecurityTests
{
    private static Task<IPAddress[]> Resolve(params string[] addresses)
        => Task.FromResult(addresses.Select(IPAddress.Parse).ToArray());

    [Theory]
    [InlineData("http://localhost/x")]
    [InlineData("http://127.0.0.1/x")]
    [InlineData("http://[::1]/x")]
    [InlineData("http://10.0.0.1/x")]
    [InlineData("http://172.16.0.1/x")]
    [InlineData("http://192.168.1.1/x")]
    [InlineData("http://169.254.169.254/latest/meta-data")]
    [InlineData("ftp://example.com/x")]
    [InlineData("file:///etc/passwd")]
    [InlineData("/relative")]
    public async Task Blocks_local_or_disallowed_urls(string url)
    {
        var safe = await WebsiteConnector.IsSafeUrlAsync(url, _ => Resolve("93.184.216.34"));
        Assert.False(safe);
    }

    [Fact]
    public async Task Blocks_hostname_resolving_to_private_ip()
    {
        var safe = await WebsiteConnector.IsSafeUrlAsync("https://example.com/", _ => Resolve("192.168.1.10"));
        Assert.False(safe);
    }

    [Fact]
    public async Task Allows_public_https_url()
    {
        var safe = await WebsiteConnector.IsSafeUrlAsync("https://example.com/", _ => Resolve("93.184.216.34"));
        Assert.True(safe);
    }
}