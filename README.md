# ai-mcp-platform

Enterprise Knowledge Platform — Ingest → Organize → Search → Expose via MCP.

**Local-only development by default.** Do not use AWS/Azure/GCP, managed databases, or other paid cloud services for routine development. Use Docker Desktop + local containers and local emulators (e.g., Floci for AWS-shaped APIs) until the product is explicitly ready for controlled cloud deployment.

## Overview

Ingests knowledge from websites, PDFs, GitHub, and more. Transforms content into structured assets and sections. Exposes everything through REST API and MCP so AI agents can query with citations.

## Tech Stack

- .NET 10
- PostgreSQL (data + full-text search; local container image includes `pgvector` for future local hybrid search)
- AngleSharp (HTML parsing)

## Local development (no cloud)

### Prerequisites

- **.NET 10 SDK** (repo currently builds with the installed SDK).
- **Docker Desktop for Windows** — required if you run the local Postgres/Floci stack via `docker compose`.
  - Docker Desktop on Windows uses a Linux backend; **WSL2 backend is the normal/recommended setup** on modern Windows. Install Docker Desktop and follow its prompts (it may enable/install WSL2). If you cannot use Docker Desktop/WSL2, you can run Postgres another local way (e.g., native local Postgres service) as long as the connection string points to a **local** host; the app’s safety check blocks non-local DB hosts by default.
- No AWS account/credentials required for local dev.

### 1) Start local infrastructure

```powershell
cd products/ai-mcp-platform
docker compose up -d postgres
```

This starts local Postgres on `127.0.0.1:5432` (`ai_mcp_platform` / `postgres` / `postgres` dev defaults in compose — local only). Data is stored in the `ai_mcp_data` Docker volume.

Optional (future AWS-local testing only, **off by default**):

```powershell
docker compose --profile aws-local up -d floci
```

Floci runs locally at `http://127.0.0.1:4566`. Do **not** create real AWS resources; point AWS SDKs to the local endpoint only when implementing AWS-shaped adapters.

### 2) Configure secrets (never commit credentials)

The API refuses to start without `ConnectionStrings:Default` and `ApiKey`.

```powershell
dotnet user-secrets set "ConnectionStrings:Default" "Host=127.0.0.1;Port=5432;Database=ai_mcp_platform;Username=postgres;Password=postgres;" --project src/Api/EnterpriseKnowledgePlatform.Api.csproj
dotnet user-secrets set "ApiKey" "<strong-local-dev-key>" --project src/Api/EnterpriseKnowledgePlatform.Api.csproj
```

You may also use environment variables: `ConnectionStrings__Default`, `ApiKey`.

### 3) Run the API

```powershell
dotnet run --project src/Api/EnterpriseKnowledgePlatform.Api.csproj
```

API endpoints (require `X-Api-Key`):

```powershell
curl -H "X-Api-Key: <strong-local-dev-key>" "http://localhost:12366/search?q=test"
```

### Local-only safety guard

Startup blocks non-local endpoints by default (`CloudSafety:AllowCloud=false`): DB host must be local (`localhost`/`127.0.0.1`/`::1`/local container host), and configured `*Endpoint*`/AWS URLs must target local or emulator hosts (`localhost`, `floci`, `localstack`). **Do not** set `CloudSafety__AllowCloud=true` until you have explicit billing/resource controls and intentionally move to a controlled cloud environment.

### Validation

```powershell
dotnet test products/ai-mcp-platform/ai-mcp-platform.sln
dotnet list products/ai-mcp-platform/ai-mcp-platform.sln package --vulnerable --include-transitive
```

## Roadmap

See `docs/01-Overview/Roadmap.md`

## Security

See `SECURITY-GAPS.md` and follow local-only development rules above.
