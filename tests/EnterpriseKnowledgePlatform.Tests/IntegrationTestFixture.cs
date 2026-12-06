using System.Net.Http.Headers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Testcontainers.PostgreSql;
using EnterpriseKnowledgePlatform.Infrastructure.Persistence;

namespace EnterpriseKnowledgePlatform.Tests;

/// <summary>
/// Integration test fixture that starts a real PostgreSQL container and the API.
/// </summary>
public class IntegrationTestFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgresContainer = new PostgreSqlBuilder()
        .WithImage("pgvector/pgvector:pg16")
        .WithDatabase("ai_mcp_platform")
        .WithUsername("postgres")
        .WithPassword("postgres")
        .WithPortBinding(5432, true)
        .Build();

    internal WebApplicationFactory<Program>? _factory;
    private HttpClient? _client;
    private string _apiKey = "test-api-key";

    public HttpClient Client => _client ?? throw new InvalidOperationException("Fixture not initialized. Call InitializeAsync first.");
    public string ApiKey => _apiKey;
    public string ConnectionString => _postgresContainer.GetConnectionString();

    public async Task InitializeAsync()
    {
        await _postgresContainer.StartAsync();

        // Build configuration dictionary
        var configDict = new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = ConnectionString,
            ["ApiKey"] = _apiKey,
            ["GitHub:Token"] = "",
            ["CloudSafety:AllowCloud"] = "true"
        };

        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                // Set configuration via ConfigureAppConfiguration which runs before services are built
                builder.ConfigureAppConfiguration((context, config) =>
                {
                    config.AddInMemoryCollection(configDict!);
                });
                builder.ConfigureServices(services =>
                {
                    // Remove existing DbContext registration
                    var descriptor = services.SingleOrDefault(d => d.ServiceType == typeof(DbContextOptions<AppDbContext>));
                    if (descriptor != null)
                        services.Remove(descriptor);

                    // Add test database
                    services.AddDbContext<AppDbContext>(options =>
                        options.UseNpgsql(ConnectionString, x => x.MigrationsHistoryTable("__EFMigrationsHistory", "ai_mcp")));
                });
            });

        // Create client using factory - this ensures proper test server integration
        _client = _factory.CreateClient();
        _client.BaseAddress = _factory.Server.BaseAddress;
        _client.DefaultRequestHeaders.Add("X-Api-Key", _apiKey);
        _client.DefaultRequestHeaders.Authorization = null;

        // Debug: verify the header is set
        Console.WriteLine($"[IntegrationTestFixture] Client DefaultRequestHeaders X-Api-Key: {string.Join(", ", _client.DefaultRequestHeaders.GetValues("X-Api-Key") ?? [])}");

        // Apply migrations
        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await dbContext.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        _client?.Dispose();
        _factory?.Dispose();
        await _postgresContainer.DisposeAsync();
    }
}

/// <summary>
/// Collection fixture for xUnit to share the test container across tests.
/// </summary>
[CollectionDefinition("Integration")]
public class IntegrationCollection : ICollectionFixture<IntegrationTestFixture>
{
}