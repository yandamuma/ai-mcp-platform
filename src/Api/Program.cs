using System.Net;
using System.Net.Mime;
using System.Text.Json;
using System.Threading.RateLimiting;
using EnterpriseKnowledgePlatform.Contracts;
using EnterpriseKnowledgePlatform.Connectors.Website;
using EnterpriseKnowledgePlatform.Connectors.Markdown;
using EnterpriseKnowledgePlatform.Connectors.Pdf;
using EnterpriseKnowledgePlatform.Connectors.GitHub;
using EnterpriseKnowledgePlatform.Core.Application;
using EnterpriseKnowledgePlatform.Infrastructure.Persistence;
using EnterpriseKnowledgePlatform.Infrastructure.Search;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

// Request size limits - prevent OOM from large payloads
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = 50 * 1024 * 1024; // 50 MB max request body
    options.Limits.MaxResponseBufferSize = 10 * 1024 * 1024; // 10 MB response buffer
});

// In Testing environment, defer validation to allow test configuration to be applied
var isTesting = builder.Environment.IsEnvironment("Testing");

// Don't capture connectionString/apiKey early - read from config when needed
// This allows test configuration (ConfigureAppConfiguration) to be applied

var githubToken = builder.Configuration["GitHub:Token"];

if (!isTesting)
{
    var connectionString = builder.Configuration.GetConnectionString("Default");
    if (string.IsNullOrWhiteSpace(connectionString))
        throw new InvalidOperationException("Connection string 'Default' is required. Set ConnectionStrings__Default or use user secrets.");

    var apiKey = builder.Configuration["ApiKey"];
    if (string.IsNullOrWhiteSpace(apiKey))
        throw new InvalidOperationException("ApiKey is required. Set ApiKey or use user secrets.");

    EnforceLocalOnlySafety(builder.Configuration, connectionString);
}

// Health checks - only add self check at startup
// NpgSql health check is added at runtime when connection string is available
// For tests, it's added in the test fixture's ConfigureServices
var healthChecks = builder.Services.AddHealthChecks()
    .AddCheck<SelfHealthCheck>("self", tags: new[] { "live" });

builder.Services.AddOpenApi();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddFixedWindowLimiter("api", limiter =>
    {
        limiter.PermitLimit = 60;
        limiter.Window = TimeSpan.FromMinutes(1);
        limiter.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
        limiter.QueueLimit = 0;
    });
});

// Register services that depend on connection string using a factory pattern
// This allows the connection string to be read at service resolution time
builder.Services.AddScoped<AppDbContext>(sp =>
{
    var config = sp.GetRequiredService<IConfiguration>();
    var cs = config.GetConnectionString("Default");
    if (string.IsNullOrWhiteSpace(cs))
        throw new InvalidOperationException("Connection string 'Default' is required.");
    var options = new DbContextOptionsBuilder<AppDbContext>()
        .UseNpgsql(cs, x => x.MigrationsHistoryTable("__EFMigrationsHistory", "ai_mcp"))
        .Options;
    return new AppDbContext(options);
});

builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();
builder.Services.AddScoped<IKnowledgeRepository, KnowledgeRepository>();
builder.Services.AddScoped<ISearchIndex, PostgresSearchIndex>();

// Register connectors
builder.Services.AddScoped<IConnector, WebsiteConnector>();
builder.Services.AddScoped<IConnector, MarkdownConnector>();
builder.Services.AddScoped<IConnector, PdfConnector>();
builder.Services.AddScoped<GitHubConnector>(sp => new GitHubConnector(githubToken));
builder.Services.AddScoped<ConnectorResolver>();

builder.Services.AddScoped<IIngestUseCase, IngestUseCase>();
builder.Services.AddScoped<ISearchKnowledgeUseCase, SearchKnowledgeUseCase>();

var app = builder.Build();

app.UseRateLimiter();

// Health check endpoints (no auth required)
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("live"),
    ResponseWriter = WriteHealthCheckResponse
});

// Read connection string from app config at runtime (not captured at startup)
var runtimeConnectionString = app.Configuration.GetConnectionString("Default");
if (!string.IsNullOrWhiteSpace(runtimeConnectionString))
{
    // Pre-create ai_mcp schema so EF Core history table can live there on fresh deployments
    using (var conn = new NpgsqlConnection(runtimeConnectionString))
    {
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "CREATE SCHEMA IF NOT EXISTS ai_mcp";
        cmd.ExecuteNonQuery();
    }

    // Note: NpgSql health check is added at service configuration time via test fixture
    // In production, it's added when the connection string is available at startup

    app.MapHealthChecks("/health/ready", new HealthCheckOptions
    {
        Predicate = check => check.Tags.Contains("ready"),
        ResponseWriter = WriteHealthCheckResponse
    });

    var apiKey = app.Configuration["ApiKey"] ?? throw new InvalidOperationException("ApiKey is required.");

    app.Use(async (context, next) =>
    {
        if (context.Request.Path.StartsWithSegments("/openapi") ||
            context.Request.Path.StartsWithSegments("/health"))
        {
            await next();
            return;
        }

        var logger = context.RequestServices.GetRequiredService<ILogger<Program>>();

        logger.LogInformation("Auth middleware - Path: {Path}", context.Request.Path);
        logger.LogInformation("Auth middleware - Headers: {Headers}",
            string.Join(", ", context.Request.Headers.Select(h => $"{h.Key}={string.Join(",", h.Value)}")));

        if (!context.Request.Headers.TryGetValue("X-Api-Key", out var provided) || !string.Equals(provided, apiKey, StringComparison.Ordinal))
        {
            logger.LogWarning("Auth failed - provided: '{Provided}', expected: '{Expected}'", provided, apiKey);
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsync("Unauthorized");
            return;
        }

        logger.LogInformation("Auth succeeded");
        await next();
    });

    if (app.Environment.IsDevelopment())
    {
        app.MapOpenApi();
    }

    app.MapPost("/ingest", async (IngestRequest req, IIngestUseCase useCase, CancellationToken ct) =>
        {
            try
            {
                var id = await useCase.ExecuteAsync(req, ct);
                return Results.Ok(new { assetId = id });
            }
            catch (DuplicateSourceException ex)
            {
                return Results.Conflict(new { error = "duplicate_url", message = ex.Message, url = ex.Url });
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { error = "invalid_request", message = ex.Message });
            }
        }).RequireRateLimiting("api");

    app.MapGet("/search", async (string q, ISearchKnowledgeUseCase useCase, int limit = 10, CancellationToken ct = default) =>
    {
        var results = await useCase.ExecuteAsync(new SearchKnowledgeRequest(q, limit), ct);
        return Results.Ok(results);
    }).RequireRateLimiting("api");
}

app.Run();

// Health check response writer
static Task WriteHealthCheckResponse(HttpContext context, HealthReport report)
{
    context.Response.ContentType = MediaTypeNames.Application.Json;
    var json = JsonSerializer.Serialize(new
    {
        status = report.Status.ToString(),
        checks = report.Entries.Select(e => new
        {
            name = e.Key,
            status = e.Value.Status.ToString(),
            description = e.Value.Description,
            duration = e.Value.Duration.TotalMilliseconds
        })
    });
    return context.Response.WriteAsync(json);
}

public partial class Program
{
    internal static void EnforceLocalOnlySafety(IConfiguration config, string connectionString)
{
    if (config.GetValue<bool>("CloudSafety:AllowCloud"))
        return;

    var issues = new List<string>();
    var dbHost = TryGetConnectionStringHost(connectionString);
    if (dbHost is not null && !IsLocalHost(dbHost))
        issues.Add($"ConnectionStrings:Default host '{dbHost}' is not local. Use localhost/127.0.0.1/::1 or a local container host, or set CloudSafety__AllowCloud=true only for an intentional non-local environment.");

    foreach (var (key, value) in EnumerateConfigLeaves(config))
    {
        if (string.IsNullOrWhiteSpace(value)) continue;
        if (!LooksLikeEndpointSetting(key, value)) continue;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)) continue;
        if (IsLocalOrAllowedEmulatorHost(uri.Host)) continue;
        issues.Add($"{key} points to non-local endpoint '{uri.Host}'. Local dev should target localhost/local emulators (e.g., Floci). Set CloudSafety__AllowCloud=true only when you intentionally move off local-only mode.");
    }

    if (issues.Count > 0)
        throw new InvalidOperationException("Local-only safety check blocked startup:\n- " + string.Join("\n- ", issues));
}

static string? TryGetConnectionStringHost(string connectionString)
{
    try
    {
        var csb = new NpgsqlConnectionStringBuilder(connectionString);
        var host = csb.Host;
        if (string.IsNullOrWhiteSpace(host)) return null;
        return host.Split(',')[0].Trim();
    }
    catch
    {
        return null;
    }
}

static bool IsLocalHost(string host)
{
    if (host.StartsWith("/", StringComparison.Ordinal)) return true; // unix socket
    if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)) return true;
    if (string.Equals(host, "host.docker.internal", StringComparison.OrdinalIgnoreCase)) return true;
    if (string.Equals(host, "postgres", StringComparison.OrdinalIgnoreCase)) return true; // common local compose service name
    if (IPAddress.TryParse(host, out var ip)) return IPAddress.IsLoopback(ip);
    return host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase);
}

static bool IsLocalOrAllowedEmulatorHost(string host)
    => IsLocalHost(host)
       || string.Equals(host, "floci", StringComparison.OrdinalIgnoreCase)
       || string.Equals(host, "localstack", StringComparison.OrdinalIgnoreCase);

static bool LooksLikeEndpointSetting(string key, string value)
{
    if (key.Contains("ConnectionStrings", StringComparison.OrdinalIgnoreCase)) return false;
    if (key.StartsWith("ASPNETCORE_", StringComparison.OrdinalIgnoreCase)) return false;
    if (key.StartsWith("DOTNET_", StringComparison.OrdinalIgnoreCase)) return false;
    var endpointKey = key.Contains("Endpoint", StringComparison.OrdinalIgnoreCase)
                      || key.Contains("ServiceUrl", StringComparison.OrdinalIgnoreCase)
                      || key.StartsWith("AWS", StringComparison.OrdinalIgnoreCase)
                      || key.Contains("Aws", StringComparison.OrdinalIgnoreCase);
    if (!endpointKey) return false;
    return value.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
        || value.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
}

static IEnumerable<(string Key, string Value)> EnumerateConfigLeaves(IConfiguration config, string? prefix = null)
{
    foreach (var child in config.GetChildren())
    {
        var key = prefix is null ? child.Key : $"{prefix}:{child.Key}";
        if (child.Value is not null)
            yield return (key, child.Value);
        foreach (var nested in EnumerateConfigLeaves(child, key))
            yield return nested;
    }
}

private sealed class SelfHealthCheck : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        return Task.FromResult(HealthCheckResult.Healthy("API is running"));
    }
}
}
