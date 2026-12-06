using EnterpriseKnowledgePlatform.Application;
using EnterpriseKnowledgePlatform.Contracts;
using EnterpriseKnowledgePlatform.Domain;

namespace EnterpriseKnowledgePlatform.Core.Application;

public class IngestUseCase : IIngestUseCase
{
    private readonly ConnectorResolver _connectorResolver;
    private readonly IKnowledgeRepository _repo;
    private readonly IUnitOfWork _uow;
    private readonly ISearchIndex _searchIndex;

    public IngestUseCase(ConnectorResolver connectorResolver, IKnowledgeRepository repo, IUnitOfWork uow, ISearchIndex searchIndex)
    {
        _connectorResolver = connectorResolver;
        _repo = repo;
        _uow = uow;
        _searchIndex = searchIndex;
    }

    public async Task<Guid> ExecuteAsync(IngestRequest request, CancellationToken ct = default)
    {
        var connector = _connectorResolver.Resolve(request.SourceType);

        var isValid = await connector.Validate(request.Source);
        if (!isValid)
            throw new ArgumentException($"Invalid source for type '{request.SourceType}'");

        var alreadyExists = await _repo.SourceExistsAsync(request.Source, ct);
        if (alreadyExists)
            throw new DuplicateSourceException(request.Source);

        var extracted = await connector.ExtractDocumentAsync(request.Source, ct);

        var source = new Source
        {
            Id = Guid.NewGuid(),
            Name = request.SourceName,
            Type = request.SourceType,
            Url = request.Source,
            Connector = request.SourceType,
            CreatedAt = DateTime.UtcNow
        };

        var asset = new KnowledgeAsset
        {
            Id = Guid.NewGuid(),
            SourceId = source.Id,
            Title = extracted.Title,
            Summary = extracted.Summary,
            Content = extracted.Content,
            Language = extracted.Language,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        var sections = extracted.Sections
            .Select(s => new Section
            {
                Id = Guid.NewGuid(),
                AssetId = asset.Id,
                Heading = s.Heading,
                Content = s.Content,
                Order = s.Order
            })
            .ToList();

        await _repo.AddSourceAsync(source, ct);
        await _repo.AddAssetAsync(asset, ct);
        await _repo.AddSectionsAsync(sections, ct);
        await _searchIndex.IndexAsync(asset.Id, sections, ct);
        await _uow.SaveChangesAsync(ct);

        return asset.Id;
    }
}

public interface ISearchKnowledgeUseCase
{
    Task<IEnumerable<SearchResult>> ExecuteAsync(SearchKnowledgeRequest request, CancellationToken ct = default);
}

public record SearchKnowledgeRequest(string Query, int Limit = 10);

public class SearchKnowledgeUseCase : ISearchKnowledgeUseCase
{
    private readonly ISearchIndex _searchIndex;
    public SearchKnowledgeUseCase(ISearchIndex searchIndex) => _searchIndex = searchIndex;

    public Task<IEnumerable<SearchResult>> ExecuteAsync(SearchKnowledgeRequest request, CancellationToken ct = default)
        => _searchIndex.SearchAsync(request.Query, request.Limit, ct);
}

public class DuplicateSourceException : Exception
{
    public DuplicateSourceException(string url) : base($"Source already exists: {url}") { Url = url; }
    public string Url { get; }
}