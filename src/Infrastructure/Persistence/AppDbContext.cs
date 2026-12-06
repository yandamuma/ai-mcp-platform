using EnterpriseKnowledgePlatform.Contracts;
using EnterpriseKnowledgePlatform.Domain;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseKnowledgePlatform.Infrastructure.Persistence;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Source> Sources => Set<Source>();
    public DbSet<KnowledgeAsset> Assets => Set<KnowledgeAsset>();
    public DbSet<Section> Sections => Set<Section>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Source>(b =>
        {
            b.HasKey(s => s.Id);
            b.HasIndex(s => s.Url).IsUnique();
        });

        modelBuilder.Entity<KnowledgeAsset>(b =>
        {
            b.HasKey(a => a.Id);
            b.HasIndex(a => a.SourceId);
            b.HasIndex(a => a.Title);
        });

        modelBuilder.Entity<Section>(b =>
        {
            b.HasKey(s => s.Id);
            b.HasIndex(s => s.AssetId);
            b.HasIndex(s => new { s.AssetId, s.Order });
        });

        modelBuilder.HasDefaultSchema("ai_mcp");
    }
}

public class UnitOfWork(AppDbContext db) : IUnitOfWork
{
    public Task<int> SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}
