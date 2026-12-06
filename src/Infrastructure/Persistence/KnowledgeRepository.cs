using EnterpriseKnowledgePlatform.Contracts;
using EnterpriseKnowledgePlatform.Domain;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseKnowledgePlatform.Infrastructure.Persistence;

public class KnowledgeRepository : IKnowledgeRepository
{
    private readonly AppDbContext _db;
    public KnowledgeRepository(AppDbContext db) => _db = db;

    public Task AddSourceAsync(Source source, CancellationToken ct = default)
    {
        _db.Sources.Add(source);
        return Task.CompletedTask;
    }

    public Task AddAssetAsync(KnowledgeAsset asset, CancellationToken ct = default)
    {
        _db.Assets.Add(asset);
        return Task.CompletedTask;
    }

    public Task AddSectionsAsync(IEnumerable<Section> sections, CancellationToken ct = default)
    {
        _db.Sections.AddRange(sections);
        return Task.CompletedTask;
    }

    public async Task<bool> SourceExistsAsync(string url, CancellationToken ct = default)
    {
        return await _db.Sources.AnyAsync(s => s.Url == url, ct);
    }
}
