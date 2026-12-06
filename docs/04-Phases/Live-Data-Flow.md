# Data Flow: Sources → Assets → Sections

## Overview

This document describes how data flows through the three core tables and API endpoints in the AI-MCP Platform.

---

## Table Relationships

```
Sources (1) ──────< Assets (N) ──────< Sections (M)
   │                   │                  │
   │                   │                  └─ SearchVector (tsvector)
   │                   │                       │
   │                   │                       └─ A-weight: Heading
   │                   │                       └─ C-weight: Content (TODO)
   │                   │
   │                   └─ Title, Summary, Full Content
   │
   └─ Name, BaseUrl, Connector Type
```

### Foreign Key Chain
```
Sections.AssetId → Assets.Id → Assets.SourceId → Sources.Id
```

---

## Table Schemas

### Sources
| Column | Type | Description |
|--------|------|-------------|
| `Id` | UUID | Primary key |
| `Name` | text | Human-readable source name |
| `Type` | text | Connector type (website, markdown, github, etc.) |
| `Url` | text | Base URL of the source |
| `Connector` | text | Connector identifier |
| `CreatedAt` | timestamptz | Creation timestamp |

### Assets
| Column | Type | Description |
|--------|------|-------------|
| `Id` | UUID | Primary key |
| `SourceId` | UUID | FK → Sources.Id |
| `Title` | text | Document title (from `<title>` or first heading) |
| `Summary` | text | Optional summary |
| `Content` | text | **Legacy** — full concatenated content (redundant with Sections) |
| `Language` | text | Detected language |
| `CreatedAt` | timestamptz | Creation timestamp |
| `UpdatedAt` | timestamptz | Last update timestamp |

### Sections
| Column | Type | Description |
|--------|------|-------------|
| `Id` | UUID | Primary key |
| `AssetId` | UUID | FK → Assets.Id |
| `Heading` | text | Section heading (h1-h3) |
| `Content` | text | Section body content |
| `Order` | int | Ordinal position in document |
| `SearchVector` | tsvector | **FTS index** — weighted: `setweight(to_tsvector(Heading), 'A') \|\| setweight(to_tsvector(Content), 'C')` |

---

## API Endpoint Flows

### POST /ingest
**Request:** `{ "sourceName": string, "url": string }`

**Flow:**
```
1. WebsiteConnector.ExtractDocumentAsync(url)
   ├─ Downloads HTML
   ├─ Parses <title>, <meta>, <h1>-<h3>
   └─ Returns ExtractedDocument { Title, Sections[] }

2. KnowledgeRepository.AddSourceAsync(source)
   └─ INSERT INTO "Sources" → returns SourceId

3. KnowledgeRepository.AddAssetAsync(asset)
   └─ INSERT INTO "Assets" (SourceId, Title, Content, ...) → returns AssetId

4. KnowledgeRepository.AddSectionsAsync(sections)
   ├─ For each section: build SearchVector (A-weight heading + C-weight content)
   └─ Bulk INSERT INTO "Sections" (AssetId, Heading, Content, Order, SearchVector)

5. Return { assetId } to client
```

### GET /search?q=...&limit=...
**Flow:**
```
1. PostgresSearchIndex.SearchAsync(query, limit)
   ├─ q_tsquery = websearch_to_tsquery(query)
   ├─ SELECT s.*, a."Title"
        FROM "Sections" s
        JOIN "Assets" a ON a."Id" = s."AssetId"
        WHERE s."SearchVector" @@ q_tsquery
        ORDER BY ts_rank(s."SearchVector", q_tsquery) DESC
        LIMIT limit
   └─ Returns: AssetId, Title, Heading, Content, Score
```

---

## Current Test Data (as of 2026-11-14)

### Sources (4)
| Id | Name | Url |
|----|------|-----|
| `2d1c2fa8-4f68-45bd-8169-9cddc50ac497` | Example | `https://example.com` |
| `2209f4f5-ee91-4470-aa2c-07e730af7d45` | Test (W3C) | `https://www.w3.org/standards/` |
| `2dc983c1-e970-487e-aa99-7588d915df05` | MDN Web Docs | `https://developer.mozilla.org/en-US/docs/Web/HTML` |
| `6b425f33-9a44-49c9-b8bb-61385f69f28e` | W3C HTML Spec | `https://www.w3.org/TR/html/` |

### Assets (4)
| Id | SourceId | Title | Notes |
|----|----------|-------|-------|
| `2e97eb26-b6f5-4212-9817-86d2b6462902` | Example | `Example` | Legacy: Content = URL |
| `97488f98-f9cb-4683-af00-b1b30982cd6a` | W3C Standards | `Web Standards \| W3C` | Full content + 4 sections |
| `734d9a1b-293b-4a41-ad3e-1cb4373f93cf` | MDN | `HTML: HyperText Markup Language \| MDN` | Full content + 1 section |
| `7c5498f7-c041-4aa6-9d7d-2d24b055f4cd` | W3C HTML Spec | `HTML Standard` | Full content + 2 sections |

### Sections (9)
| Asset | Heading | SearchVector Status |
|-------|---------|---------------------|
| Example | `Example` | **Empty** (ingested pre-FTS migration) |
| W3C Standards | `The promise of web standards` | ✅ Populated (A-weight only) |
| W3C Standards | `Why W3C web standards?` | ✅ Populated (A-weight only) |
| W3C Standards | `Value of creating standards at W3C` | ✅ Populated (A-weight only) |
| W3C Standards | `Wide array of applications` | ✅ Populated (A-weight only) |
| MDN | `HTML: HyperText Markup Language \| MDN` | ✅ Populated (A-weight only) |
| W3C HTML Spec | `Table of contents` | ✅ Populated (A-weight only) |
| W3C HTML Spec | `Full table of contents` | ✅ Populated (A-weight only) |

> **Note:** Current `SearchVector` only includes heading (A-weight). Content (C-weight) is not yet indexed — see [Known Issue](#known-issue).

---

## Known Issue: Content Weight Missing

**Current `PostgresSearchIndex.IndexAsync` builds SearchVector as:**
```sql
setweight(to_tsvector('english', Heading), 'A')
```
**Missing:**
```sql
|| setweight(to_tsvector('english', Content), 'C')
```

**Impact:** Full-text search only matches headings, not body content.

**Fix:** Update `PostgresSearchIndex.IndexAsync` to include C-weight content, then rebuild vectors for existing sections.

---

## Files Involved

| Layer | File |
|-------|------|
| Domain | `src/Core/Domain/Entities.cs` |
| Contracts | `src/Core/Contracts/Interfaces.cs` |
| Connectors | `src/Connectors/Website/WebsiteConnector.cs` |
| Application | `src/Core/Application/IngestAndSearch.cs` |
| Persistence | `src/Infrastructure/Persistence/KnowledgeRepository.cs` |
| Search | `src/Infrastructure/Search/PostgresSearchIndex.cs` |
| API | `src/Api/Program.cs` |
| Migration | `src/Infrastructure/Persistence/Migrations/20261110052137_AddSearchVector.cs` |

---

## Next Steps

1. **Fix SearchVector** to include content (C-weight) — enables body-text search
2. **Add Markdown/PDF/GitHub connectors** (Phase 2)
3. **Implement IStorageService** for optional file-based content storage
4. **Build MCP server** with `search_knowledge` / `get_asset_content` tools (Phase 6)

---

## Phase Evolution (Living Document)

This document is updated at the end of each phase to reflect the current architecture.

| Phase | Scope | Expected Changes to This Doc |
|-------|-------|------------------------------|
| **Phase 1** ✅ | Website ingestion + FTS keyword search | Baseline (this version) |
| **Phase 2** | PDF, Markdown, Word connectors | Add connector types to `Sources.Type`; same tables/flow |
| **Phase 3** | Metadata, Sections, Relationships, Tags | New tables: `Tags`, `AssetRelationships`; extend `ExtractedDocument`; new API endpoints |
| **Phase 4** | Hybrid search (pgvector) | `Sections` adds `embedding` vector column; `PostgresSearchIndex` → `HybridSearchIndex`; `ISearchIndex` adds semantic search |
| **Phase 5** | Embeddings (Bedrock/OpenAI) | Embedding generation pipeline; `Assets` stores model/metadata; reranking in search |
| **Phase 6** | MCP Server | New tools: `search_knowledge`, `get_asset_content`; same underlying data; new transport layer |

### Update Checklist (Per Phase)
- [ ] New columns/tables added
- [ ] New connector types in `Sources.Type`
- [ ] `ExtractedDocument` schema changes
- [ ] `ISearchIndex` / `IKnowledgeRepository` interface changes
- [ ] New API endpoints
- [ ] Migration files referenced
- [ ] Test data snapshot updated