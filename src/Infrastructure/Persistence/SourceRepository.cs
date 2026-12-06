using EnterpriseKnowledgePlatform.Domain;
using EnterpriseKnowledgePlatform.Contracts;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseKnowledgePlatform.Infrastructure.Persistence;

public class SourceRepository : IConnector
{
    private readonly AppDbContext _db;
    public SourceRepository(AppDbContext db) => _db = db;

    public bool CanHandle(string sourceType) => sourceType == "website";
    public Task<string> Extract(string source) => Task.FromResult(source);
    public Task<Metadata?> GetMetadata(string source) => Task.FromResult<Metadata?>(null);
    public Task<string> GetContent(string source) => Task.FromResult(string.Empty);
    public Task<bool> Validate(string source) => Task.FromResult(Uri.TryCreate(source, UriKind.Absolute, out _));
    public Task<ExtractedDocument> ExtractDocumentAsync(string source, CancellationToken ct = default)
    {
        var doc = new ExtractedDocument(
            Title: source,
            Summary: string.Empty,
            Content: source,
            Language: "en",
            Metadata: null,
            Sections: new[] { new ExtractedSection(Heading: source, Content: source, Order: 1) });
        return Task.FromResult(doc);
    }
}
