using EnterpriseKnowledgePlatform.Domain;

namespace EnterpriseKnowledgePlatform.Contracts;

public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public interface IKnowledgeRepository
{
    Task AddSourceAsync(Source source, CancellationToken ct = default);
    Task AddAssetAsync(KnowledgeAsset asset, CancellationToken ct = default);
    Task AddSectionsAsync(IEnumerable<Section> sections, CancellationToken ct = default);
    Task<bool> SourceExistsAsync(string url, CancellationToken ct = default);
}

public interface IConnector
{
    bool CanHandle(string sourceType);
    Task<string> Extract(string source);
    Task<Metadata?> GetMetadata(string source);
    Task<string> GetContent(string source);
    Task<bool> Validate(string source);
    Task<ExtractedDocument> ExtractDocumentAsync(string source, CancellationToken ct = default);
}

public record ExtractedSection(string Heading, string Content, int Order, string? Language = null);

public record ExtractedDocument(
    string Title,
    string Summary,
    string Content,
    string Language,
    Metadata? Metadata,
    IReadOnlyList<ExtractedSection> Sections);

public interface ISearchIndex
{
    Task IndexAsync(Guid assetId, IEnumerable<Section> sections, CancellationToken ct = default);
    Task<IEnumerable<SearchResult>> SearchAsync(string query, int limit = 10, CancellationToken ct = default);
}

public record SearchResult(Guid AssetId, string Title, string SectionHeading, string SectionContent, double Score);

public interface IStorageService
{
    Task<string> SaveFileAsync(Stream stream, string fileName, string contentType, CancellationToken ct = default);
    Task<Stream?> GetFileAsync(string fileId, CancellationToken ct = default);
}

public interface IIngestUseCase
{
    Task<Guid> ExecuteAsync(IngestRequest request, CancellationToken ct = default);
}

public record IngestRequest(string SourceName, string SourceType, string Source);