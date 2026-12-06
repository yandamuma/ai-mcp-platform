# System Architecture

The platform is organized around five core subsystems:

1. **Connector Framework** — Ingests knowledge from any source (Website, PDF, Markdown, GitHub, etc.)
2. **Processing Engine** — Transforms raw content into structured knowledge (Extract → Normalize → Enrich → Validate → Persist → Index → Publish)
3. **Knowledge Repository** — Stores structured knowledge assets (Sources, Knowledge Assets, Sections, Metadata, Relationships, Versions)
4. **Search Engine** — Makes knowledge searchable (PostgreSQL FTS initially, OpenSearch later)
5. **API Gateway** — Exposes knowledge through REST API and MCP Server

## Data Flow

```
Source → Connector → Processing Pipeline → Knowledge Repository → Search Index → REST API / MCP Server
```

## Tech Stack

- .NET 10
- PostgreSQL (relational data + full-text search + pgvector for embeddings later)
- AngleSharp (HTML parsing)
- MCP SDK (for Phase 6)
