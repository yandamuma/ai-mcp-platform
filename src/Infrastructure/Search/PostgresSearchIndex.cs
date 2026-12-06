using System.Data;
using EnterpriseKnowledgePlatform.Contracts;
using EnterpriseKnowledgePlatform.Domain;
using EnterpriseKnowledgePlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace EnterpriseKnowledgePlatform.Infrastructure.Search;

public class PostgresSearchIndex : ISearchIndex
{
    private readonly AppDbContext _db;
    private readonly ILogger<PostgresSearchIndex> _logger;

    public PostgresSearchIndex(AppDbContext db, ILogger<PostgresSearchIndex> logger)
    {
        _db = db;
        _logger = logger;
    }

    public Task IndexAsync(Guid assetId, IEnumerable<Section> sections, CancellationToken ct = default)
    {
        foreach (var section in sections)
            section.SearchVector = BuildTsVector(section.Heading, section.Content);
        return Task.CompletedTask;
    }

    public async Task<IEnumerable<SearchResult>> SearchAsync(string query, int limit = 10, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query))
            return Enumerable.Empty<SearchResult>();

        var normalized = query.Trim();
        var conn = _db.Database.GetDbConnection() as NpgsqlConnection;
        if (conn is null)
            throw new InvalidOperationException("Expected a PostgreSQL connection.");

        await using (conn)
        {
            if (conn.State != ConnectionState.Open)
                await conn.OpenAsync(ct);

            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT a.""Id"" AS AssetId, a.""Title"", s.""Heading"", s.""Content"",
                       ts_rank(to_tsvector(s.""SearchVector""), websearch_to_tsquery(@query)) AS Rank
                FROM ""ai_mcp"".""Sections"" s
                JOIN ""ai_mcp"".""Assets"" a ON a.""Id"" = s.""AssetId""
                WHERE to_tsvector(s.""SearchVector"") @@ websearch_to_tsquery(@query)
                ORDER BY Rank DESC
                LIMIT @limit";
            var pQuery = cmd.CreateParameter();
            pQuery.ParameterName = "@query";
            pQuery.Value = normalized;
            cmd.Parameters.Add(pQuery);

            var pLimit = cmd.CreateParameter();
            pLimit.ParameterName = "@limit";
            pLimit.Value = limit;
            cmd.Parameters.Add(pLimit);

            var results = new List<SearchResult>();
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                results.Add(new SearchResult(
                    reader.GetGuid(0),
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetDouble(4)));
            }
            return results;
        }
    }

    private static string BuildTsVector(string heading, string content)
    {
        var headingTokens = Tokenize(heading);
        var contentTokens = Tokenize(content);

        var weighted = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in headingTokens.Distinct(StringComparer.OrdinalIgnoreCase))
            weighted[t] = "A";
        foreach (var t in contentTokens.Distinct(StringComparer.OrdinalIgnoreCase))
            weighted.TryAdd(t, "C");

        if (weighted.Count == 0)
            return string.Empty;

        var parts = new List<string>();
        foreach (var (token, weight) in weighted)
            parts.Add($"{Escape(token)}:{weight}");
        return string.Join(" ", parts);
    }

    private static IEnumerable<string> Tokenize(string? value)
    {
        if (string.IsNullOrEmpty(value))
            yield break;

        var current = new List<char>();
        foreach (var ch in value.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch))
            {
                current.Add(ch);
            }
            else
            {
                if (current.Count > 1)
                    yield return new string(current.ToArray());
                current.Clear();
            }
        }
        if (current.Count > 1)
            yield return new string(current.ToArray());
    }

    private static string Escape(string token)
    {
        return token.Replace("'", "''");
    }
}