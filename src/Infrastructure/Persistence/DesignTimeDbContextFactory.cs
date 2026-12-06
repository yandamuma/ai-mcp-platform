using Microsoft.EntityFrameworkCore;

namespace EnterpriseKnowledgePlatform.Infrastructure.Persistence;

/// <summary>
/// Design-time helper used by the EF tooling to build migrations.
/// NOTE: In .NET 10 the IDesignTimeDbContextFactory interface is not
/// shipped by default; this factory is invoked via the dotnet-ef
/// --context flag when needed. Kept minimal so the runtime build is
/// not affected.
/// </summary>
public class DesignTimeDbContextFactory
{
    public AppDbContext Create(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("CONNECTIONSTRING_DEFAULT")
            ?? "Host=localhost;Port=5432;Database=ai_mcp_platform;Username=postgres;Password=postgres";

        var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>();
        optionsBuilder.UseNpgsql(connectionString, x => x.MigrationsHistoryTable("__EFMigrationsHistory", "ai_mcp"));

        return new AppDbContext(optionsBuilder.Options);
    }
}