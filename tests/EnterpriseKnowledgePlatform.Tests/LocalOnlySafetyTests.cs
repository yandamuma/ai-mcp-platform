using System.Collections.Generic;
using Microsoft.Extensions.Configuration;

namespace EnterpriseKnowledgePlatform.Tests;

public class LocalOnlySafetyTests
{
    [Fact]
    public void Blocks_non_local_database_host()
    {
        var config = new ConfigurationBuilder().Build();
        var ex = Assert.Throws<InvalidOperationException>(() => Program.EnforceLocalOnlySafety(config, "Host=prod-db.example.com;Database=x;Username=u;Password=p"));
        Assert.Contains("Local-only safety check blocked startup", ex.Message);
    }

    [Fact]
    public void Allows_local_database_host()
    {
        var config = new ConfigurationBuilder().Build();
        Program.EnforceLocalOnlySafety(config, "Host=127.0.0.1;Database=ai_mcp_platform;Username=postgres;Password=postgres");
    }

    [Fact]
    public void Blocks_non_local_aws_endpoint_unless_explicitly_allowed()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["AWS_ENDPOINT_URL"] = "https://s3.amazonaws.com" })
            .Build();
        var ex = Assert.Throws<InvalidOperationException>(() => Program.EnforceLocalOnlySafety(config, "Host=localhost;Database=x;Username=u;Password=p"));
        Assert.Contains("AWS_ENDPOINT_URL", ex.Message);
    }

    [Fact]
    public void Allows_local_floci_endpoint()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["AWS_ENDPOINT_URL"] = "http://127.0.0.1:4566" })
            .Build();
        Program.EnforceLocalOnlySafety(config, "Host=localhost;Database=x;Username=u;Password=p");
    }

    [Fact]
    public void Allows_cloud_only_when_explicit_flag_set()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["CloudSafety:AllowCloud"] = "true",
                ["AWS_ENDPOINT_URL"] = "https://s3.amazonaws.com"
            })
            .Build();
        Program.EnforceLocalOnlySafety(config, "Host=prod-db.example.com;Database=x;Username=u;Password=p");
    }
}