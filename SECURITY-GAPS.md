# Security Gaps & Known Issues

## Addressed (2026-11-07)

- **Hardcoded DB credentials** — `src/Api/appsettings.json` no longer contains a password; `src/Api/Program.cs` requires `ConnectionStrings:Default` (set `ConnectionStrings__Default` env var or use .NET User Secrets).
- **API authentication** — API endpoints require `X-Api-Key` matching configured `ApiKey` (except `/openapi` in development). Set `ApiKey` env var / user secrets.
- **SSRF (website connector)** — `src/Connectors/Website/WebsiteConnector.cs` validates scheme (http/https only), blocks localhost/loopback/link-local/RFC1918/CGNAT/multicast/reserved addresses, and resolves hostnames to reject private targets before fetch.
- **Rate limiting** — fixed-window limiter (60 req/min, no queue) applied to `/ingest` and `/search`.

## Remaining / Follow-ups

- [ ] Enforce HTTPS and tighter host allowlisting for production ingestion targets (if product policy requires).
- [ ] Consider per-client API keys, rotation, and audit logging.
- [ ] Add request body/URL length limits and ingestion timeouts.
- [ ] Ensure redirects cannot reach blocked addresses (AngleSharp/fetch pipeline hardening).
- [ ] Add integration tests for auth/rate limiting and DB-backed flows (Testcontainers).

## Operational notes

Local dev (example):
- `dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Port=5432;Database=ai_mcp_platform;Username=postgres;Password=postgres;" --project src/Api/EnterpriseKnowledgePlatform.Api.csproj`
- `dotnet user-secrets set "ApiKey" "<strong-random-key>" --project src/Api/EnterpriseKnowledgePlatform.Api.csproj`

`docker-compose.yml` runs Postgres on `localhost:5432` with database `ai_mcp_platform` (dev defaults). Do not commit real credentials.
