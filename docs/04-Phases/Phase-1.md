# Phase 1 — Local-Only Ingestion & Keyword Search

Status: **Complete** (verified end-to-end against a running PostgreSQL + API)

## Scope

Phase 1 delivers a working local-only pipeline: ingest a URL, extract real content into sections, and search those sections with PostgreSQL full-text search.

## What Was Implemented

### 1. Real website extraction (`WebsiteConnector.cs`)
- Downloads HTML via `HttpClient` with gzip/deflate support and charset detection
- Parses `<title>`, `<meta name="author|keywords|modified">`, and `<h1>`–`<h3>` headings
- Splits content into `ExtractedSection` records (heading + body text + order)
- Falls back to full body text when no headings are present
- Rejects non-HTTP(S) URLs, loopback, `localhost`, and RFC 1918/private IP ranges (SSRF guard)

### 2. Structured extraction contract (`Interfaces.cs`)
- Added `ExtractedDocument` and `ExtractedSection` records
- Added `IConnector.ExtractDocumentAsync` to the connector interface

### 3. Ingest use case (`IngestAndSearch.cs`)
- `IngestUrlUseCase` now calls `ExtractDocumentAsync` instead of storing the URL as content
- Builds `Source`, `KnowledgeAsset`, and `Section` entities from the parsed document
- Stores `Summary` and `Language` extracted from the page

### 4. PostgreSQL full-text search (`PostgresSearchIndex.cs`)
- `IndexAsync` builds a weighted `tsvector` per section:
  - `A` weight for heading tokens
  - `C` weight for content tokens
- `SearchAsync` uses `websearch_to_tsquery` + `ts_rank` with a `@@` match
- Raw SQL executed through `NpgsqlConnection` for full control over the query plan
- Tokenizer lowercases and splits on non-alphanumeric characters (min 2 chars)

### 5. Migration (`20261110052137_AddSearchVector`)
- Adds nullable `SearchVector text` column to `ai_mcp.Sections`
- Already applied to the running database

## Verification

API running on `http://localhost:12366` (dev profile).

### Ingest
```bash
curl -X POST http://localhost:12366/ingest \
  -H "X-Api-Key: 1147797Um@1" \
  -H "Content-Type: application/json" \
  -d '{"sourceName":"Test","url":"https://www.w3.org/standards/"}'
```
Response: `{"assetId":"97488f98-f9cb-4683-af00-b1b30982cd6a"}`

### Search — single keyword
```bash
curl "http://localhost:12366/search?q=standards&limit=5" \
  -H "X-Api-Key: 1147797Um@1"
```
Returns 3 ranked sections with `assetId`, `title`, `sectionHeading`, `sectionContent`, `score`.

### Search — multi-word (AND semantics)
```bash
curl "http://localhost:12366/search?q=web+standards+w3c&limit=5" \
  -H "X-Api-Key: 1147797Um@1"
```
Returns 1 result with a higher score (0.26 vs 0.06), confirming heading matches (A-weight) outrank content matches (C-weight).

### Build & tests
- Full solution builds with 0 errors
- All 17 existing tests pass (`dotnet test`)

## Files Changed

| File | Change |
|------|--------|
| `src/Core/Contracts/Interfaces.cs` | Added `ExtractedDocument`, `ExtractedSection`, `IConnector.ExtractDocumentAsync` |
| `src/Connectors/Website/WebsiteConnector.cs` | Real HTML download + heading parsing + SSRF guard |
| `src/Core/Application/IngestAndSearch.cs` | `IngestUrlUseCase` extracts real content; `SearchKnowledgeUseCase` delegates to search index |
| `src/Infrastructure/Search/PostgresSearchIndex.cs` | Weighted `tsvector` indexing + `websearch_to_tsquery` search |
| `src/Infrastructure/Persistence/Migrations/20261110052137_AddSearchVector.cs` | Adds `SearchVector` column |
| `src/Core/Domain/Entities.cs` | Added `SearchVector` property to `Section` |

## Known Limitations

- `websearch_to_tsquery` requires PostgreSQL 10+ (available in pg16 image)
- No stemming or language-specific configuration (defaults to `public` `simple` config)
- Single-connector implementation (website only); Markdown/PDF/GitHub connectors are stubs

## Next

Per the roadmap, the natural follow-ups are:
1. **Markdown / PDF / GitHub connectors** (Phase 2)
2. **MCP server** with `search_knowledge` and `get_asset_content` tools (Phase 6)