using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Xunit;

namespace EnterpriseKnowledgePlatform.Tests;

[Collection("Integration")]
public class IntegrationTests
{
    private readonly IntegrationTestFixture _fixture;
    private readonly HttpClient _client;

    public IntegrationTests(IntegrationTestFixture fixture)
    {
        _fixture = fixture;
        _client = fixture.Client;
    }

    [Fact]
    public async Task Health_Live_ReturnsHealthy()
    {
        var response = await _client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var content = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Healthy", content.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Health_Ready_ReturnsHealthyWhenDbAvailable()
    {
        var response = await _client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var content = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Healthy", content.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Ingest_RequiresApiKey()
    {
        var client = _fixture._factory!.CreateClient(); // No API key
        var request = new { sourceType = "website", source = "https://example.com" };

        var response = await client.PostAsJsonAsync("/ingest", request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Ingest_RejectsInvalidSourceType()
    {
        var request = new { sourceType = "invalid", source = "test" };

        // Debug: check if the API key header is present
        var headers = _client.DefaultRequestHeaders;
        Console.WriteLine($"[Test] Client headers count: {headers.Count()}");
        foreach (var h in headers)
        {
            Console.WriteLine($"[Test] Header: {h.Key} = {string.Join(", ", h.Value)}");
        }

        var response = await _client.PostAsJsonAsync("/ingest", request);

        Console.WriteLine($"[Test] Response status: {response.StatusCode}");
        var content = await response.Content.ReadAsStringAsync();
        Console.WriteLine($"[Test] Response content: {content}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Search_RequiresApiKey()
    {
        var client = _fixture._factory!.CreateClient(); // No API key

        var response = await client.GetAsync("/search?q=test");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Search_ReturnsEmptyResults_WhenNoData()
    {
        var response = await _client.GetAsync("/search?q=nonexistent&limit=5");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var content = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Array, content.ValueKind);
        Assert.Equal(0, content.GetArrayLength());
    }
}