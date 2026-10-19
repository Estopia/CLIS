# CLIS Backend

Early Development. Not for clinical use. Synthetic data only.

The classic `CLIS.sln` contains exactly ten .NET 10 projects. Production dependency
direction is Domain (independent), Application -> Domain, Contracts (independent),
Infrastructure -> Application/Domain, API -> Application/Infrastructure/Contracts,
Worker -> Application/Infrastructure and AnalyzerSimulator (independent). The
three xUnit projects cover declared architecture, the System metadata query and
HTTP/configuration/Worker lifecycle behaviour. Architecture guards inspect project
XML, so unused prohibited references cannot evade the checks.

## Local Commands

Use SDK 10.0.402, pinned in the repository-root `global.json` with `latestPatch`
roll-forward and no previews. The bootstrap installation lives only in ignored
`.tools/dotnet`; no global install is required. From the repository root:

```sh
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_NOLOGO=1
export DOTNET_ROOT="$PWD/.tools/dotnet"
export PATH="$DOTNET_ROOT:$PATH"
dotnet restore backend/CLIS.sln --locked-mode
dotnet build backend/CLIS.sln --no-restore
dotnet test backend/CLIS.sln --no-build --no-restore
dotnet run --project backend/src/Clis.Api
dotnet run --project backend/src/Clis.Worker
dotnet run --project backend/tools/Clis.AnalyzerSimulator
dotnet run --project backend/tools/Clis.AnalyzerSimulator -- --help
```

For an installed SDK, omit `DOTNET_ROOT`/`PATH` overrides. The
`node scripts/dotnet.mjs` wrapper also selects the repository-local SDK.
Stop each long-running host with Ctrl+C. Local API launch settings use
`http://localhost:5000`; no browser opens automatically. An explicit override is
`dotnet run --project backend/src/Clis.Api -- --urls http://localhost:5001`.
There is no Worker HTTP port and no polling or message consumption.

## Public Bootstrap Contract

- `GET /health`: process liveness only, `200 Healthy`; no SQL/cloud readiness claim.
- `GET /api/v1/system/info`: exactly `{"name":"CLIS API","product":"Cloud Laboratory Information System","status":"ok"}`.
- Development only: `/openapi/v1.json` and CORS for exactly
  `http://localhost:3000`, with no credentials. The correlation response header is
  exposed. Changing a web origin requires a deliberate CORS change and tests.
- Production: no CORS middleware or OpenAPI route. Both bootstrap endpoints
  remain explicitly public. New mapped endpoints require delegated authentication
  by default; no clinical endpoint exists. Unknown routes still return safe 404.
- Errors, including missing routes, use safe Problem Details with `traceId` and
  `correlationId`; no exception details, request paths or bodies are returned.
- A single `X-Correlation-ID` may contain 1-128 ASCII letters/digits or `._-`.
  Missing/invalid/multiple values are replaced by a generated identifier. The
  value is echoed and scoped into JSON logs, never trusted as identity.

## Disabled Integrations

Both hosts default to `Persistence:Enabled=false`, an empty
`ConnectionStrings:Clis`, `Observability:Enabled=false` and an empty
`Observability:ConnectionString`. SQL Server registration is conditional; the
prepared `ClisDbContext` has no entities, migrations, startup connection or
database health check. Explicitly enabled persistence requires a connection string.
No startup schema creation is implemented.

Supported Application Insights SDK registration is opt-in in both hosts. Explicit
enablement also requires `Observability:ConnectionString`; an unrelated
`APPLICATIONINSIGHTS_CONNECTION_STRING` alone does not enable telemetry. Tests
override persistence and telemetry configuration after environment providers so
neither can be enabled by the developer's shell. No telemetry exporter or cloud
discovery is registered by default. Do not log patient data by default.

API `AzureAd:Enabled=false` prevents token acceptance and metadata discovery.
`TenantId`, `ClientId` and `Audience` remain blank; `AllowedClientIds` defaults to
an empty list. Corresponding environment names
use double underscores, for example `AzureAd__TenantId`. Do not enable the live
integration without separate permission. Enabled configuration requires a valid
tenant/API client ID, an exact matching v2 API audience and an explicit non-empty
list of approved caller GUIDs. Future environment configuration uses indexed names
such as `AzureAd__AllowedClientIds__0`; no real values are supplied here. A token's
single v2 `azp` must match an approved client. Restart after changing the list.
The supported JWT
handler verifies signature, issuer, audience and lifetime; delegated access also
requires `clis.access`. Laboratory permission checks use server-owned membership,
not browser headers or token organisation claims. The shipped membership provider
denies all requests. Only tests replace it with synthetic grants and static OIDC
metadata; no test login or protected probe route ships in the API. See
[ADR-0007](../docs/architecture/decisions/ADR-0007-identity-and-tenancy.md).
Worker `Messaging:Enabled=false` is configuration preparation only, not a message
bus implementation. No Azure clients, FHIR synchronisation or analyzer protocols
exist. Real health data and cloud integration require separately authorised work.

## Reproducible Checks

```sh
dotnet restore backend/CLIS.sln --locked-mode
dotnet build backend/CLIS.sln --configuration Release --no-restore
dotnet test backend/CLIS.sln --configuration Release --no-build --no-restore --logger trx --results-directory backend/TestResults --collect:"XPlat Code Coverage" --settings backend/coverage.runsettings
dotnet format whitespace backend/CLIS.sln --verify-no-changes --no-restore
```

Use `dotnet format whitespace backend/CLIS.sln --no-restore` to fix native
whitespace. Coverage excludes generated source (including OpenAPI's generated
XML-comment infrastructure), not handwritten host setup. Lockfiles exist for all ten projects, including dependency-free
projects. Package versions are centralised. `System.Security.Cryptography.Pkcs`
is transitively pinned to 10.0.13 because SQLClient's minimum 9.0.11 dependency
triggers NuGet security advisories; vulnerability checks are not suppressed.

API and Worker Dockerfiles use the repository root as build context, pinned .NET
10 images, locked restores and non-root runtime users. API listens on HTTP 8080;
Worker has no ingress/port. Container execution/publishing is not part of this
bootstrap. A future hosting decision must constrain allowed host names and
explicitly trusted proxies, terminate TLS and implement real authentication.
Live Entra login, browser sessions and persistent audited membership remain gates.
No forwarded-header trust is configured here.
