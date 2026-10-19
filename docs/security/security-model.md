# Security Model

**Early Development. Synthetic data only. Not for clinical use.** This document states bootstrap safeguards and future evaluation needs, not a production security assurance or compliance claim.

**Do not log patient data by default.**

## Bootstrap State

The API access-control foundation is implemented and tested with offline signed tokens. Authentication is disabled by default and the shipped membership provider denies all laboratory access. `GET /health` and `GET /api/v1/system/info` are explicitly public, non-sensitive bootstrap endpoints. Development-only OpenAPI is tooling, not a clinical API. No business endpoint or mock login exists. Live Microsoft Entra sign-in, browser sessions and persistent membership remain unimplemented and separately gated; offline validation is not evidence of connected identity readiness.

[ADR-0007](../architecture/decisions/ADR-0007-identity-and-tenancy.md) records the single-directory model, exact API token validation, delegated scope, server-owned `(tid, oid)` membership, organisation/laboratory permissions and future same-origin session boundary. A route/header or stale token laboratory claim cannot grant membership. The default policy protects new mapped endpoints; future business routes must additionally require their explicit laboratory permission and pass the verified scope into persistence. No browser token storage, test authentication handler or in-application token issuer is introduced.

Enabled authentication also requires an explicit `AzureAd:AllowedClientIds`
allow-list. The cryptographically validated token must identify one approved v2
calling application in `azp`; this never grants user or laboratory permission on
its own. Default configuration has an empty list and authentication disabled.
Changing approval configuration requires a restart. This is a local control, not
evidence of real Entra consent, confidential-client authentication or live login.

Persistence, messaging and Application Insights export are disabled by default. Local startup must need no database, Azure credentials or directory lookup. Structured local logs are for diagnostics; no application analytics are included. Set the [tooling telemetry opt-outs](../development/getting-started.md#restore) before installation and builds.

## Required Safeguards

- Use synthetic fixtures only. Never place real patient records, organisation datasets, tenant/subscription identifiers, credentials or private keys in source, logs, tests, examples, screenshots or artifacts.
- Keep request/response bodies, clinical values, tokens and connection strings out of diagnostic logs. Sanitise errors; do not return stack traces or exception details. Correlation IDs are bounded untrusted input, not proof of identity.
- Future hosted workloads should use separate least-privilege managed identities and narrowly scoped data permissions. Do not share administrative identities between API, Worker and deployment operators.
- Use an approved secret store for unavoidable secrets. Keep local populated environment files untracked. `NEXT_PUBLIC_*` values are browser-visible and cannot hold secrets. Do not create placeholder secret values that appear valid.
- Use secure transport in future hosting; local HTTP is restricted to development. Container API definitions require HTTPS ingress externally and port 8080 internally. CORS limits browser origins; it is not an access-control substitute.
- Separate development, test, staging and production configuration, identities, data and audit access. Do not copy production records to development or assume environment naming proves isolation.
- Preserve clinical history in future changes. Record who changed what, when and why, with attributable validation/release decisions. Diagnostic logs do not replace an audit trail. Do not silently overwrite historical results or hide validation failures.
- Review dependencies and lockfile changes. Weekly grouped Dependabot updates and CI are maintenance measures, not a claim that paid security tooling, vulnerability monitoring or full supply-chain assurance is configured.

## Azure Boundary

Current permission covers infrastructure **code only**. No Azure login, account query, resource or resource-group creation, deployment/what-if, Entra directory object, remote database change or container push is permitted. Managed identities and role assignments in Bicep are declarations, not evidence of provisioned access.

Control-plane Azure RBAC does not create SQL contained users or database `GRANT` permissions. Private network paths, Entra administration, SQL data-plane permissions, image provenance and real application authentication are separate future gates. Storage/SQL/Key Vault/FHIR restricted defaults do not establish working private connectivity. See [Azure definitions](../architecture/azure.md).

## Before Real Health Data

Evaluate and document legal basis and controller/processor responsibilities, data minimisation, tenant/laboratory isolation, retention and deletion rules, backup expiry, access revocation, data-subject requests and export. Assess whether a data protection impact assessment (DPIA) is required and establish data processing agreements (DPAs), subprocessors, residency and transfer safeguards where applicable.

Complete threat modelling, authentication/authorisation and isolation testing, encryption/key management and rotation, audit protection, monitoring without payload leakage, restore testing, vulnerability response and incident/breach response procedures. Resolve conflicts between lawful clinical record retention, corrections and deletion rather than implementing destructive defaults. Agree ownership, escalation and operational evidence before processing actual records.

None of those evaluations is completed by this bootstrap. See [regulatory notes](../compliance/regulatory-notes.md) for the separate intended-purpose assessment.
