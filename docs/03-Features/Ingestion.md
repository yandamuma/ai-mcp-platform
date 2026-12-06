# Knowledge Ingestion

## Website Connector
- Accept a URL
- Download HTML
- Extract main content (strip boilerplate)
- Parse headings (H1–H3) into sections
- Save as Knowledge Asset with Sections

## Processing Pipeline

```
Extract → Normalize → Enrich → Validate → Persist → Index → Publish
```

- **Extract** — Get raw content from source
- **Normalize** — Convert to common internal representation
- **Enrich** — Detect headings, language, metadata, summary
- **Validate** — Reject empty or invalid content
- **Persist** — Store asset and sections in database
- **Index** — Create full-text search index
- **Publish** — Emit events for downstream consumers
