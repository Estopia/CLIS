# CLIS Engineering Safeguards

CLIS is owned by Estopia Engineering Ltd. Treat this as potentially production healthcare software, even during bootstrap. It is **Early Development**, **not for clinical use**, and restricted to **synthetic data only**.

## Required Practice

1. Follow the authorised bootstrap scope. The [original PRD](CLIS-Product-and-Requirements.md) supplies product context, not permission to implement clinical features. Preserve it unchanged; do not begin the next milestone without authorisation.
2. Use only synthetic records and fixtures. Never introduce real patient data, customer datasets, real tenant/subscription identifiers or credentials into source, tests, screenshots, logs or documentation.
3. **Do not log patient data by default.** Do not log request/response bodies, tokens, connection strings, credentials or clinical payloads. Correlation identifiers are diagnostic context, not identity.
4. Never commit secrets, private keys, certificates, populated environment files or generated build output. Keep browser-visible `NEXT_PUBLIC_*` values non-secret. Use managed identity and an approved secret store in future hosting.
5. Use Node.js 24.x, the exact pnpm version in `packageManager`, strict TypeScript, Next.js App Router, Sass and IBM Carbon. Do not introduce Tailwind or a competing UI framework without an accepted architecture decision record (ADR).
6. Keep route content server-rendered where possible; isolate interactive Carbon components behind small client boundaries. Centralise HTTP access in the API client rather than scattering `fetch` through UI components.
7. Preserve the .NET modular monolith. Domain must have no infrastructure or framework dependency; Application depends on Domain, not Infrastructure. Keep Contracts independent. Prefer explicit module boundaries over premature microservices.
8. Azure SQL is the planned primary application store. FHIR R4 is an interoperability model, not the internal relational persistence model. Do not create clinical entities, migrations or FHIR synchronisation during bootstrap.
9. Never overwrite clinical history silently. Future result corrections, validation decisions, configuration changes and report releases must be attributable, auditable and preserve earlier states.
10. Never hide validation failures, fabricate clinical results or present placeholder counts as live clinical status. Do not add silent overrides or unreviewable automation.
11. The local API access-control foundation is implemented, but authentication is disabled by default and the membership provider denies all access. Real Entra sign-in, browser sessions and persistent membership remain unimplemented and permission-gated. Permit only explicitly public, non-sensitive bootstrap endpoints for now; no mock identity, dummy authorisation or business endpoint before the First Result access gate is met.
12. Keep default startup and tests independent of Azure, SQL, Docker and credentials. Optional telemetry remains disabled; no product analytics or clinical payload export. Prepare integrations only where the bootstrap explicitly requires them.
13. Use meaningful tests for changed behaviour and architecture contracts. Keep code readable; avoid empty scaffolding, speculative abstractions and unnecessary frameworks. Do not claim unrun tests passed.
14. Use British English in prose and UI copy while preserving external identifiers, API fields and product names. Follow Carbon patterns and WCAG 2.2 AA expectations; test keyboard navigation, focus, contrast and narrow layouts. Do not claim full accessibility without evidence.
15. Preserve others' changes and ownership boundaries. Do not delete work, reset history, create branches/worktrees, commit, push, add a licence or make certification/production-readiness claims unless explicitly requested.
16. **Azure permission is infrastructure code only.** Without a separate explicit future request, never authenticate, query accounts/subscriptions, create resource groups/resources or Entra objects, run deployments/what-if/remote validation, push containers or use Azure-connected CI. Do not add login, deployment or publishing targets. Local Bicep compilation and public tool downloads are permitted; compilation is not deployment validation.
17. Record material architecture changes in an ADR and keep documentation consistent with actual code. Before real health-data processing, obtain the required security, tenancy, privacy, regulatory and operational evaluations; do not infer compliance from technical controls.

## Local Checks

Set telemetry opt-outs before installation or tooling:

```sh
export NEXT_TELEMETRY_DISABLED=1
export IBM_TELEMETRY_DISABLED=true
export DOTNET_CLI_TELEMETRY_OPTOUT=1
pnpm install --frozen-lockfile
pnpm backend:restore --locked-mode
pnpm lint
pnpm typecheck
pnpm web:test
pnpm build
pnpm --dir apps/web exec playwright install chromium
pnpm web:smoke
pnpm backend:build
pnpm backend:test
pnpm infra:build
pnpm format:check
```

Use [getting started](docs/development/getting-started.md) for host commands and [the test strategy](docs/testing/strategy.md) for verification limits. Run focused checks first. Do not format the PRD or unrelated owners' files. Infrastructure outputs belong only in ignored `.artifacts`; transient compilation fixtures are not deployable identities or images.
