# Clean Architecture

## Domain Model

```
Source
↓
Knowledge Asset
├── Metadata
├── Sections
├── Relationships
├── Versions
├── Tags
└── Source Information
```

### Domain Entities

- **Source** — Origin of knowledge (Id, Name, Type, Url, Connector, CreatedAt)
- **KnowledgeAsset** — Imported knowledge (Id, SourceId, Title, Summary, Content, Language, CreatedAt, UpdatedAt)
- **Section** — Part of an asset (Id, AssetId, Heading, Content, Order)
- **Metadata** — Author, dates, keywords, tags

## Folder Structure

```
src/
├── Core/
│   ├── Domain/
│   ├── Application/
│   └── Contracts/
├── Infrastructure/
│   ├── Persistence/
│   ├── Storage/
│   └── Search/
├── Connectors/
│   ├── Website/
│   ├── Pdf/
│   ├── Markdown/
│   └── GitHub/
├── Processing/
│   ├── Extractors/
│   ├── Parsers/
│   ├── Chunkers/
│   └── Indexers/
├── Api/
└── Mcp/
```

## Core Principles

1. Keep the domain independent
2. Connectors are replaceable
3. AI is optional
4. MCP is an adapter
5. Build incrementally
6. Prefer composition over inheritance
7. Keep infrastructure outside the domain
