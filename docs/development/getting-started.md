# Getting Started

This is a synthetic-only engineering bootstrap, not a clinical system. Run commands from the repository root unless stated otherwise. Do not connect to a real laboratory, cloud account or database.

## Tool Selection

- Git and Node.js 24.x are required. Select Node 24 using your existing version manager; `.nvmrc` records the major version. Do not substitute another Node major or install tooling globally with elevated permissions.
- Use pnpm 12.3.4, pinned by root `packageManager`. Use an existing pnpm installation or an available Corepack installation to select the pinned version. Corepack is not assumed to ship with Node 24.
- Use .NET SDK 10.0.402 as pinned by `global.json`. The repository wrapper checks `.tools/dotnet` first, then `dotnet` on `PATH`. A matching system SDK is sufficient; a repository-local installation is optional. Direct `dotnet` commands need the selected SDK on `PATH`.
- A local standalone Bicep 0.48.1 compiler is the bootstrap infrastructure tool. It is not required for normal application development. The infrastructure script selects the local compiler; see its [tooling notes](../../infrastructure/bicep/README.md).
- Docker, SQL Server/LocalDB, Azure CLI, an Azure subscription and `.env` secrets are not application prerequisites. No global permissions or cloud authentication are needed.

## Restore

Set optional tooling telemetry off **before** package installation, restore and builds:

```sh
export NEXT_TELEMETRY_DISABLED=1
export IBM_TELEMETRY_DISABLED=true
export DOTNET_CLI_TELEMETRY_OPTOUT=1
pnpm install --frozen-lockfile
pnpm backend:restore --locked-mode
```

`pnpm install` is the normal dependency-maintenance command when intentionally updating manifests and the lockfile together. Use `--frozen-lockfile` for a fresh checkout and CI. Review any dependency build-script approval explicitly; do not globally enable scripts to bypass a failure. `make setup` wraps the frozen pnpm installation and locked .NET restore; it does not install SDKs or cloud resources.

## Run Locally

Run the web and API in separate terminals:

```sh
pnpm web:dev
node scripts/dotnet.mjs run --project backend/src/Clis.Api
```

Open `http://localhost:3000`. The API listens at `http://localhost:5000`. Bootstrap requests can be checked locally:

```sh
curl --fail http://localhost:5000/health
curl --fail http://localhost:5000/api/v1/system/info
```

`/health` is process liveness, not dependency readiness. System info returns `name: CLIS API`, `product: Cloud Laboratory Information System`, `status: ok`. These non-sensitive bootstrap endpoints are public. The API access-control foundation is tested offline but disabled by default (`AzureAd:Enabled=false`); membership denies all laboratory access. Do not enable live identity without separate permission. See [ADR-0007](../architecture/decisions/ADR-0007-identity-and-tenancy.md). OpenAPI is available only in Development.

Run the other hosts as needed:

```sh
node scripts/dotnet.mjs run --project backend/src/Clis.Worker
node scripts/dotnet.mjs run --project backend/tools/Clis.AnalyzerSimulator
node scripts/dotnet.mjs run --project backend/tools/Clis.AnalyzerSimulator -- --help
```

The Worker logs lifecycle events and waits for cancellation; stop it with Ctrl+C. The simulator prints its development-ready status and that no analyser protocol is configured, then exits. It does not produce results or connect to instruments. `make web`, `make api`, `make worker` and `make simulator` wrap the corresponding commands.

### URLs and Configuration

`NEXT_PUBLIC_CLIS_API_URL` defaults to `http://localhost:5000`. An optional local environment file may override it; the frontend example contains no secrets. `NEXT_PUBLIC_*` values are browser-public and substituted at build time. They are not a secure secret store or a runtime deployment configuration mechanism. Restart development or rebuild after changing them.

Development CORS permits **exactly `http://localhost:3000`**, not arbitrary localhost ports, HTTPS, `127.0.0.1` or wildcard origins. It is not enabled in Production. CORS is not authentication.

If a port is occupied, leave other people's processes alone. To use another API port, disable its launch profile and update the frontend value in the same session:

```sh
ASPNETCORE_ENVIRONMENT=Development node scripts/dotnet.mjs run --project backend/src/Clis.Api --no-launch-profile -- --urls http://localhost:5001
NEXT_PUBLIC_CLIS_API_URL=http://localhost:5001 pnpm web:dev
```

The explicit environment assignment retains Development-only CORS/OpenAPI when bypassing the launch profile; without it the default is Production. For a shell-only web check, `pnpm web:dev --port 3001` is possible, but browser-to-API calls from it are blocked by the existing CORS policy. Authorise and test an explicit local CORS configuration change before using a different web origin; do not loosen the shared policy globally. The shell does not automatically call the API.

HTTP ports here are local development choices. The API container definition uses port 8080; the Worker has no HTTP ingress. Container builds are optional and no registry publishing is authorised.

## Tests and Checks

```sh
pnpm web:lint
pnpm web:typecheck
pnpm web:test
pnpm web:build
pnpm --dir apps/web exec playwright install chromium
pnpm web:smoke
pnpm backend:build
pnpm backend:test
pnpm format:check
pnpm infra:build
```

On a Linux CI runner, use `pnpm --dir apps/web exec playwright install --with-deps chromium` to install browser system dependencies. On developer machines, follow any missing-library guidance for the platform; do not silently request elevated permissions. The small smoke suite uses `apps/web/playwright.config.ts` and manages its own local web process.

Root `lint`, `typecheck` and `build` are frontend aliases. `make build` builds frontend and backend; `make test` runs API-client and backend tests, **not** browser smoke tests. `pnpm check`/`make check` combine lint, typecheck, client tests, frontend build, backend tests, local infrastructure compilation and global formatting; run `pnpm web:smoke` separately. The original PRD is excluded from automatic formatting.

The backend CI-equivalent sequence is:

```sh
node scripts/dotnet.mjs restore backend/CLIS.sln --locked-mode
node scripts/dotnet.mjs build backend/CLIS.sln --configuration Release --no-restore
node scripts/dotnet.mjs test backend/CLIS.sln --configuration Release --no-build
```

## SQL Test Environment

The access-store SQL suites need `CLIS_SQL_TESTS=required` and
`CLIS_TEST_SQL_CONNECTION`. Without them they are skipped and the default run
stays independent of Azure and SQL. The connection must target a dedicated
synthetic-only SQL Server or Azure SQL Database instance whose login may
`CREATE DATABASE`; never commit it. Each test class creates one database named
`clis_access_<guid>` and drops it afterwards. Killing a run leaves that database
behind, so check the server and delete leftovers. The schema comes from the EF
Core migration, applied by the test fixture and by an explicit migration command
against an explicitly supplied connection, never at application startup.
Provisioning such a host needs your approval first.

## Local Infrastructure Checks

If the pinned standalone compiler is not already available, the local installer downloads and verifies the public Bicep release without contacting Azure accounts:

```sh
node scripts/install-bicep.mjs
```

Then compile locally:

```sh
pnpm infra:build
```

The script compiles the main template, local modules and all four environment parameter examples into ignored `.artifacts`. Required image/admin values are supplied as **transient synthetic syntax fixtures** to the child compiler process; they are not Azure identities or usable images and are not written into committed parameter examples.

The operation is local compilation, not Azure validation or deployment. It cannot establish permissions, network reachability, resource-name availability, regional capacity or runtime security. Do not run Azure login, account queries, deployment, what-if, resource creation, Entra registration or container pushes. See [Azure architecture](../architecture/azure.md), [security](../security/security-model.md) and [test limits](../testing/strategy.md).
