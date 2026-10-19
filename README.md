# CLIS Cloud Laboratory Information System

**Owned by Estopia Engineering Ltd.**  
**Status: Early Development. Not for clinical use.**

CLIS is a laboratory information system in early development. This repository bootstraps the engineering foundation, not a functioning clinical product. Use synthetic data only. Placeholder counts and module pages do not represent laboratory activity.

## Local Development

Prerequisites: Git, Node.js 24.x, pnpm 12.3.4 and the .NET 10 SDK selected by `global.json` (10.0.402). The .NET wrapper prefers an optional repository-local installation in `.tools/dotnet`, otherwise `dotnet` on `PATH`. A local Bicep compiler is needed only for infrastructure checks.

No Azure account, database, Docker or `.env` file is required for application startup or tests. Turn off optional tool telemetry before installation:

```sh
export NEXT_TELEMETRY_DISABLED=1
export IBM_TELEMETRY_DISABLED=true
export DOTNET_CLI_TELEMETRY_OPTOUT=1
pnpm install --frozen-lockfile
pnpm backend:restore --locked-mode
```

Run each long-lived process in its own terminal:

```sh
make web        # http://localhost:3000
make api        # http://localhost:5000
make worker
make simulator # Prints its development status and exits
```

The API exposes public, non-sensitive bootstrap endpoints: `GET /health` and `GET /api/v1/system/info`. The [local access-control foundation](docs/architecture/decisions/ADR-0007-identity-and-tenancy.md) is implemented and tested offline, but disabled by default with a deny-all membership provider. Live sign-in, browser sessions and clinical endpoints are not implemented. `/health` reports process liveness, not database or cloud readiness.

```sh
pnpm lint
pnpm typecheck
pnpm web:test
pnpm build
pnpm --dir apps/web exec playwright install chromium
pnpm web:smoke
pnpm backend:build
pnpm backend:test
pnpm format:check
pnpm infra:build
```

Infrastructure checks compile local Bicep into ignored `.artifacts` output. They do not deploy, authenticate to Azure or prove deployability. See [getting started](docs/development/getting-started.md) for tool selection, port changes, browser dependencies and individual commands.

## Architecture

The frontend uses Next.js App Router, React, strict TypeScript, Sass and IBM Carbon. The .NET 10 backend is a modular monolith with separate API and Worker hosts. Azure SQL is the planned primary application store; FHIR R4 is the interoperability model, not the primary database. Azure infrastructure is code only; this bootstrap creates or modifies no Azure resources.

```text
apps/web/                      Next.js application shell and smoke tests
backend/CLIS.sln                Ten .NET projects
backend/src/                    API, Application, Contracts, Domain, Infrastructure, Worker
backend/tests/                  Domain, Application and Integration tests
backend/tools/                  Analyzer Simulator shell
infrastructure/bicep/           Local modules and environment parameter examples
scripts/                       Local orchestration and compilation
docs/                          Architecture, development, product, security and testing
```

## Documentation

- [Product scope and original requirements](docs/product/README.md)
- [Architecture and accepted decisions](docs/architecture/overview.md)
- [Azure definitions and deferred production gates](docs/architecture/azure.md)
- [Development setup](docs/development/getting-started.md)
- [Bootstrap validation and limits](docs/development/bootstrap-validation.md)
- [Test strategy](docs/testing/strategy.md)
- [Next milestone: First Result](docs/superpowers/plans/2026-10-18-first-result.md)
- [Security model](docs/security/security-model.md)
- [Regulatory evaluation notes](docs/compliance/regulatory-notes.md)
- [Engineering safeguards](AGENTS.md)

Patient, order and specimen workflows, persistence, authentication, analyser protocols, validation rules, reporting and FHIR synchronisation remain future work. No certification, regulatory compliance or production-readiness claim is made.
