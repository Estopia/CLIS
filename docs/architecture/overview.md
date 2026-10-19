# Architecture Overview

CLIS bootstraps a Next.js/Carbon shell and a .NET 10 modular monolith. The [product requirements](../../CLIS-Product-and-Requirements.md) describe the longer-term product, not implemented clinical behaviour. All current usage is synthetic-only and not for clinical use.

## Logical Architecture

Solid arrows show local application/project relationships. Dotted arrows show future integration boundaries, not active connections or deployed resources.

```mermaid
flowchart TD
    Web[Next.js and Carbon shell] --> Client[Central API client]
    Client -. explicit caller only .-> Api[ASP.NET Core API]
    Api --> Application[Application modules]
    Api --> Contracts[Independent API contracts]
    Api --> Infrastructure[Infrastructure adapters]
    Worker[Worker host] --> Application
    Worker --> Infrastructure
    Infrastructure --> Application
    Infrastructure --> Domain[Isolated Domain]
    Application --> Domain
    Infrastructure -. persistence disabled .-> SQL[(Azure SQL - primary store)]
    Infrastructure -. future integration .-> Bus[Service Bus]
    Infrastructure -. future reports .-> Blob[Blob Storage]
    Worker -. future interoperability .-> FHIR[FHIR R4 service]
    Simulator[Standalone Analyzer Simulator shell]
```

The shell does not automatically call the API. The simulator has no CLIS project dependency or analyser protocol yet. No Azure deployment is represented here.

## Project Boundaries

| Project                | Direct CLIS project dependencies       | Bootstrap responsibility                                        |
| ---------------------- | -------------------------------------- | --------------------------------------------------------------- |
| Clis.Domain            | None                                   | Infrastructure-free domain boundary; no clinical model          |
| Clis.Application       | Domain                                 | `Modules/System` metadata query                                 |
| Clis.Contracts         | None                                   | Public System response contract                                 |
| Clis.Infrastructure    | Application, Domain                    | Disabled persistence and optional observability boundaries      |
| Clis.Api               | Application, Infrastructure, Contracts | Public liveness/System endpoints and safe HTTP errors           |
| Clis.Worker            | Application, Infrastructure            | Cancellation-aware host; no jobs or messaging client            |
| Clis.AnalyzerSimulator | None                                   | Development status and help; no simulated clinical measurements |

Three test projects complete the ten-project solution: Domain, Application and Integration tests. They are not deployable hosts. The pnpm workspace contains `apps/*` only; the .NET solution lives separately in `backend/CLIS.sln`.

## Implemented Bootstrap Slice

`Clis.Application/Modules/System/SystemInfoService.GetInfo()` returns immutable `SystemInformation`. The API maps this to `Clis.Contracts/System/SystemInfoResponse` at `GET /api/v1/system/info`:

```json
{
  "name": "CLIS API",
  "product": "Cloud Laboratory Information System",
  "status": "ok"
}
```

`GET /health` reports process liveness only. Development-only OpenAPI supports inspection. Neither endpoint demonstrates authentication, persistence, clinical readiness or cloud availability. The API client is configurable but does not fetch tokens or automatically issue requests.

## Local Access-Control Foundation

The subsequent authorised Task 1 increment adds offline-tested JWT validation,
default delegated authentication for new mapped endpoints and an explicit
organisation/laboratory permission handler. Application owns the membership
contract; API owns HTTP/token policy. The shipped membership provider denies all
requests and authentication is disabled by default. No clinical API, live login,
browser session or persistent membership is implied. See
[ADR-0007](decisions/ADR-0007-identity-and-tenancy.md) and the
[First Result plan](../superpowers/plans/2026-10-18-first-result.md) for open gates.

## Planned Module Catalogue

These are the PRD's potential backend modules, not generated implementations. Frontend navigation placeholders are not proof that a backend module exists.

| Area                    | Planned modules                                                   |
| ----------------------- | ----------------------------------------------------------------- |
| Access and organisation | Identity, Organizations, Administration                           |
| Laboratory workflow     | Patients, Encounters, Orders, Specimens, Preanalytics, Worklists  |
| Measurement and review  | Instruments, Results, ReferenceRanges, Validation, QualityControl |
| Specialities            | Microbiology, Hematology, Coagulation, BloodBank                  |
| Operations              | Inventory, Reports, Notifications, Audit, Analytics               |
| Exchange                | Interoperability, FHIR                                            |

Module identifiers retain the PRD spelling. Only the small System bootstrap slice currently demonstrates application module organisation. Patient/Order/Specimen workflows, barcode handling, clinical rules and the first-result journey are deferred.

## Data and Integration

Azure SQL is the planned primary transactional store. An empty EF Core SQL Server boundary does not establish a schema: no entities, migrations, schema creation or startup connection are part of bootstrap. FHIR R4 supplies the external exchange model; mappings, identifiers, reconciliation, version handling and synchronisation need explicit future design and tests. It does not replace domain modelling or SQL.

Service Bus preparation covers `analyzer-events`, `integration-events` and `notifications` queues only. There are no consumers, topics, subscriptions, analyser adapters or HL7 integrations yet. Worker startup must not poll external services.

Built-in structured local logging is available. Application Insights is opt-in and disabled by default. Do not export clinical payloads; audit history is a future product capability, distinct from diagnostic logs.

## Decisions

- [ADR-0001: Modular monolith](decisions/ADR-0001-modular-monolith.md)
- [ADR-0002: Next.js and Carbon](decisions/ADR-0002-nextjs-and-carbon.md)
- [ADR-0003: .NET backend](decisions/ADR-0003-dotnet-backend.md)
- [ADR-0004: Azure platform](decisions/ADR-0004-azure-platform.md)
- [ADR-0005: Bicep infrastructure as code](decisions/ADR-0005-bicep-infrastructure-as-code.md)
- [ADR-0006: FHIR interoperability model](decisions/ADR-0006-fhir-as-interoperability-model.md)
- [ADR-0007: Identity and laboratory access](decisions/ADR-0007-identity-and-tenancy.md)

See [Azure definitions](azure.md) for resources, costs and deferred deployment gates. Web hosting, production private networking, Front Door and caching remain undecided or deferred.
