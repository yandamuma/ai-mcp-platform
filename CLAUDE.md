# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Overview

This is a **fully implemented Enterprise Knowledge Platform** with clean architecture. The platform is in **Phase 1** of its roadmap: completed website ingestion + PostgreSQL full-text search (FTS). It's ready for Phase 2 (add Markdown/PDF/GitHub connectors) and Phase 6 (implement MCP server).

**Key Architecture:** Clean Architecture with 5 subsystems (Connectors → Processing Engine → Knowledge Repository → Search Engine → API Gateway), similar to the documented architecture but with actual implementation.

## Building and Running

### Prerequisites
- **.NET 10 SDK** (already installed)
- **Docker Desktop** for local PostgreSQL (optional but recommended)
- No AWS account/credentials required for local dev

### 1) Start local infrastructure
```bash
# Run PostgreSQL with pgvector (required for search)
docker compose up -d postgres
```
- Database: `ai_mcp_platform`, user: `postgres`/`postgres`
- Connection: `Host=localhost;Port=5432;Database=ai_mcp_platform;Username=postgres;Password=postgres;`

### 2) Configure secrets (never commit)
The API requires `ConnectionStrings:Default` and `ApiKey`.

```bash
# Option A: .NET User Secrets (recommended)
dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Port=5432;Database=ai_mcp_platform;Username=postgres;Password=postgres;" --project src/Api/EnterpriseKnowledgePlatform.Api.csproj
dotnet user-secrets set "ApiKey" "<strong-local-dev-key>" --project src/Api/EnterpriseKnowledgePlatform.Api.csproj

# Option B: Environment variables
dotnet user-secrets clear --project src/Api/EnterpriseKnowledgePlatform.Api.csproj
# Set ConnectionStrings__Default and ApiKey in shell or command prompt
```

### 3) Run the API (web UI for testing)
```bash
dotnet run --project src/Api/EnterpriseKnowledgePlatform.Api.csproj
```
- **HTTP:** http://localhost:12366/
- **HTTPS:** http://localhost:12365/
- Open API docs: http://localhost:12366/openapi

### 4) Verify setup
```bash
# Test API health (returns OpenAPI spec in dev)
curl -H "X-Api-Key: <your-api-key>" "http://localhost:12366/openapi"
```

### 5) Build & test the entire solution
```bash
cd src
dotnet build ai-mcp-platform.sln

# Run all tests (requires running Postgres and API secrets)
dotnet test products/ai-mcp-platform/ai-mcp-platform.sln
```

### 6) Run migrations (if you need them)
```bash
# Creates ai_mcp schema and applies migrations (applied automatically in the running setup)
dotnet ef migrations apply --project src/Api/EnterpriseKnowledgePlatform.Api.csproj --startup-project src/Api/EnterpriseKnowledgePlatform.Api.csproj
```

### 7) Development Tips

**Run a single test:**
```bash
cd src
# Examples of running single tests
XunitRunSettings=VSTestSettingsSelector=Default
cd tests/EnterpriseKnowledgePlatform.Tests
dotnet test EnterpriseKnowledgePlatform.Tests.csproj --filter "WebsiteConnectorSecurityTests.Blocks_public_https_url"
cd ../
dotnet test EnterpriseKnowledgePlatform.Tests.csproj --filter "LocalOnlySafetyTests.Blocks_non_local_database_host"
```

**Rebuild after new files:**
```bash
cd src
dotnet build ai-mcp-platform.sln --verbosity minimal
```

**Stop local services:**
```bash
docker compose down
```

## High-Level Architecture

### Clean Architecture Layers

```
src/
├── Core/
│   ├── Domain/      # Domain models (Source, KnowledgeAsset, Section, Metadata)
│   ├── Application/ # Use cases (IngestUseCase, SearchKnowledgeUseCase)
│   └── Contracts/   # Interfaces (IConnector, ISearchIndex, IUnitOfWork, IKnowledgeRepository)
├── Infrastructure/
│   ├── Persistence/ # AppDbContext, KnowledgeRepository, UnitOfWork
│   ├── Search/      # PostgresSearchIndex (PostgreSQL FTS with weighted search)
│   ├── Storage/     # Empty (for future object storage)
│   └── Aws/        # Empty (for future AWS adapters)
├── Connectors/
│   ├── Website/    # Real connector: HTML download + heading parsing + SSRF protection
│   ├── Markdown/    # Real connector: Markdig parsing + YAML frontmatter
│   ├── Pdf/         # Real connector: Docnet PDF extraction
│   └── GitHub/      # Real connector: Octokit with repo content fetching
├── Processing/     # Empty (extractors, parsers, chunkers, indexers containers)
├── Api/           # Web API: REST + rate limiting + API key auth + local-only safety
└── Mcp/           # Empty (MCP server container)
```

**Dependency Rules:** Dependencies flow outward and inward only — domain models have zero dependencies, contracts reference domain, infrastructure and connectors depend on contracts and domain.

### Key Patterns & Contracts

1. **IConnector Interface** (implemented by all 4 connectors):
   - `CanHandle(sourceType)` determines routing
   - `Validate(source)` rejects unsafe input
   - `ExtractDocumentAsync(source)` returns structured content
   - ConnectorResolver picks the right connector

2. **Processing Pipeline (within IngestUseCase)**:
   Source → Connector.ExtractDocumentAsync → New Source/Asset/Sections → Repository → SearchIndex.Index → Return assetId

3. **Knowledge Repository & UnitOfWork**:
   Database operations wrapped in transaction (INSERT Sources, Assets, Sections).

4. **PostgreSQL Search (FTS with pgvector schema):**
   - Sections table has SearchVector column (tsvector)
   - Index builds: Heading (A-weight) + Content (C-weight)
   - Search uses websearch_to_tsquery + ts_rank

5. **API Security & Safety**:
   - X-Api-Key header required (configurable)
   - Fixed-window rate limiter (60 req/min, no queue) on /ingest and /search
   - Local-only safety guard: blocks non-local DBs/endpoints unless CloudSafety:AllowCloud=true

## Connector System

**Available Connectors (sourceType):**
- **website** — WebsiteConnector.cs: Downloads HTML, parses headings, rejects SSRF addresses (loopback, RFC1918, private IPs)
- **markdown** — MarkdownConnector.cs: Parses Markdown with Markdig, supports YAML frontmatter for metadata
- **pdf** — PdfConnector.cs: Extracts text from PDFs with Docnet, pages become sections
- **github** — GitHubConnector.cs: Octokit client for repos/files (GitHub Enterprise token support)

**Adding a New Connector:**
1. Create directory: `src/Connectors/<NewName>/`
2. Add csproj referencing Core/Domain + Core/Contracts + any package
3. Implement `IConnector`: CanHandle(), Validate(), ExtractDocumentAsync() + simple wrappers for Extract/GetContent/GetMetadata
4. Register in `src/Api/Program.cs` (builder.Services.AddScoped<IConnector, NewConnector>)

## Search Implementation

### PostgreSQL FTS Configuration
- Schema: `ai_mcp` schema, `Sections.SearchVector` column
- Tokenizer: Lowercase, splits on non-alphanumeric (min 2 chars)
- Weights: Heading = 'A', Content = 'C'

**Known Limitation:** Content (C-weight) is not yet indexed. Use only heading (A-weight) for search.

**Verification Query Example:**
```sql
SELECT a."Id" AS AssetId, a."Title", s."Heading", s."Content", ts_rank(s."SearchVector", websearch_to_tsquery('standards')) AS Rank
FROM "ai_mcp"."Sections" s
JOIN "ai_mcp"."Assets" a ON a."Id" = s."AssetId"
WHERE s."SearchVector" @@ websearch_to_tsquery('standards')
ORDER BY Rank DESC
LIMIT 10;
```

## Testing

**Test Structure:**
- `tests/EnterpriseKnowledgePlatform.Tests/`: xUnit test project
- `WebsiteConnectorSecurityTests`: SSRF blocker unit tests
- `LocalOnlySafetyTests`: Database/endpoint safety checks
- **Integration:** Not yet (per docs). The 4 connectors are fully tested via end-to-end verification of the ingest/search flow against a running Postgres + API.

**Running Tests:**
```bash
# Tests that don't need Postgres/API (examples)
dotnet test tests/EnterpriseKnowledgePlatform.Tests/EnterpriseKnowledgePlatform.Tests.csproj --filter "WebsiteConnectorSecurityTests"
dotnet test tests/EnterpriseKnowledgePlatform.Tests/EnterpriseKnowledgePlatform.Tests.csproj --filter "LocalOnlySafetyTests"

# Integration tests (need running Postgres + API setup)
dotnet test tests/EnterpriseKnowledgePlatform.Tests/EnterpriseKnowledgePlatform.Tests.csproj --blame
```

**Writing New Tests:**
- Add test files to `tests/EnterpriseKnowledgePlatform.Tests/`
- Reference `src/Connectors/*`, `src/Core/Application/`, `src/Api/` projects
- Use fixtures/inputs already present in the repo (see Live-Data-Flow.md test data)
- Reserve names like `*SecurityTests*` for security/unit tests, `*Integration*` for flows

## Known Issues & Current State

**Phase 1:** ✅ Complete (website ingestion + keyword search)
**Phase 2:** ☐ In Progress (Markdown, PDF, GitHub connectors implemented)
**Phase 3:** ☐ Not yet (metadata, sections, relationships, tags)
**Phase 4:** ☐ Not yet (Amazon OpenSearch)
**Phase 5:** ☐ Not yet (Bedrock embeddings, semantic search)
**Phase 6:** ☐ Not yet (MCP Server)

### Current Limitations
1. **SearchVector only includes heading (A-weight) — not content (C-weight).** Must update PostgresSearchIndex.IndexAsync.
2. **No integration tests** for connectors/processing pipeline.
3. **No per-client API keys**, rotation, or audit logging.
4. **SourceRepository** in Persistence is unused (placeholder for future use).

### Testing/Verification
- API runs on http://localhost:12366 (dev profile)
- See docs/04-Phases/Phase-1.md for end-to-end ingest/search verification
- Run `docker compose up -d postgres` to use local container
- Connection must be local unless CloudSafety:AllowCloud=true

## Important Notes

**Local-Only Safety Guard:** This is very aggressive and will block startup for any non-local endpoint (including cloud databases) unless you set `CloudSafety__AllowCloud=true` and commit to intentional cloud usage.

**API Key:** Required for all non- /openapi calls. Use a strong key in local dev.

**Port Usage:** HTTP 12366 (dev), HTTPS 12365 (dev). launchSettings configures both.

**PostgreSQL Dependencies:** Requires pgvector/pgvector:pg16 image. Search depends on FTS + weight column.

**Phase Progression:** Currently on Phase 1. To add a connector for Phase 2, implement Markdown/PDF/GitHub. Use existing WebsiteConnector as reference (they have all patterns).