using EnterpriseKnowledgePlatform.Contracts;

namespace EnterpriseKnowledgePlatform.Application;

public record IngestUrlRequest(string Url, string SourceName);
public record SearchKnowledgeRequest(string Query, int Limit = 10);

public interface IIngestUrlUseCase
{
    Task<Guid> ExecuteAsync(IngestUrlRequest request, CancellationToken ct = default);
}

public interface ISearchKnowledgeUseCase
{
    Task<IEnumerable<SearchResult>> ExecuteAsync(SearchKnowledgeRequest request, CancellationToken ct = default);
}
