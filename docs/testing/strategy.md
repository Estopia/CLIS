# Test Strategy

Bootstrap tests verify a small engineering shell, not clinical safety, real integrations, regulatory compliance or production readiness. Use synthetic data only. No test requires Azure, a database, Docker or credentials.

## Current Scope

| Layer                        | Focus                                                                                                                                  | Local command                               |
| ---------------------------- | -------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------- |
| API client and configuration | Node-native tests with a controlled `fetch`; JSON success, errors, request/cancellation contracts and route configuration              | `pnpm web:test`                             |
| BFF protocol and routes      | Synthetic signed OIDC responses, callback/session/CSRF defences, atomic store contract and secure cookie response boundary             | `pnpm web:test`                             |
| Frontend static checks       | ESLint, strict TypeScript and production compilation                                                                                   | `pnpm lint`, `pnpm typecheck`, `pnpm build` |
| Browser shell                | Small Playwright Chromium smoke suite: routes/headings, navigation, mobile menu, keyboard/skip focus and console/hydration failures    | `pnpm web:smoke`                            |
| Domain architecture          | xUnit project-reference guards, including declared dependencies rather than only loaded assemblies                                     | `pnpm backend:test`                         |
| Application                  | xUnit System metadata and dependency-boundary checks                                                                                   | `pnpm backend:test`                         |
| API integration              | xUnit in-process host tests: public health/info, correlation handling, safe errors and Development/Production CORS/OpenAPI differences | `pnpm backend:test`                         |
| Infrastructure               | Local main/module/parameter compilation and structured template invariants; no Azure calls                                             | `pnpm infra:build`                          |
| Formatting                   | Supported repository source/configuration/docs; original PRD excluded                                                                  | `pnpm format:check`                         |

System metadata and the offline access-control boundary are tested. There are no clinical rule, persistence or analyser-protocol behaviours to claim as tested. The Worker lifecycle and simulator output also need local startup checks during integration; a host that compiles is not proof that cancellation or defaults behave correctly.

`AccessControlTests` adds 47 integration cases using ephemeral RSA-signed tokens,
fresh synthetic identifiers and static OIDC metadata. A rejecting backchannel
prevents external identity calls. Test-only probe endpoints verify default 401,
exact issuer/audience/signature/lifetime checks, disabled-mode rejection, scoped
403 responses, organisation/laboratory isolation, forged selection, current
membership revocation and changed laboratory access with an unchanged token.
Additional cases exercise the default delegated-scope policy and capture JWT and
membership-failure diagnostics to verify that raw tokens and sensitive exception
messages do not appear in logs or responses.
Caller cases reject missing, malformed, duplicate and unapproved `azp` claims or
legacy substitutes, and verify startup rejection of missing/invalid approval
lists. Positive token cases use an explicitly approved synthetic calling client.
Real JWT validation is not replaced by a mock authentication handler. The runnable
provider denies all membership; only the test assembly can grant fixture access.
Live login, directory account revocation, browser sessions and SQL-backed isolation
remain unverified. Run the slice with
`node scripts/dotnet.mjs test backend/tests/Clis.Integration.Tests --filter FullyQualifiedName~AccessControlTests`.

The web suite currently has 58 tests, including 46 authentication configuration,
protocol and route tests. The issuer fixture uses ephemeral RSA keys, verifies
the real client-assertion signature and forbids unknown network requests. It
exercises state/nonce/PKCE, signed ID-token validation, callback replay and
concurrent consumption, expiry, session rotation, same-origin mutations, storage
failure and safe errors. A paused-redemption regression first reproduced a
logout race; cancellation now wins before or after atomic session commit, even
when the browser has not received the new cookie. A handler-plus-engine test also
reproduced duplicate-callback cleanup losing the cancellation binding; cleanup
now cancels first and retains that binding on storage failure. NextResponse tests inspect
actual Set-Cookie headers, redirect canonicalisation, callback cleanup and
sanitised session JSON. Test fixtures are not runtime identities or durable-store
provider evidence. Node tests use the `react-server` condition for the server-only
module marker; production compilation separately enforces the server boundary.

## Browser Verification

Install Chromium with `pnpm --dir apps/web exec playwright install chromium` before running smoke tests. Linux CI uses `--with-deps`. The standard configuration is `apps/web/playwright.config.ts`; the suite owns a local web process. Do not depend on a public endpoint or a real API/database for shell tests.

Verify all 15 shell URLs, one main landmark and heading per page, visible active-route state, labelled controls, skip-link focus, keyboard usability, menu dismissal/focus and hidden-navigation tab stops. Check desktop and 320px layouts for overflow and lost content, including zoom. Assess Carbon token contrast and focused states, forced-colours behaviour and informative/decorative graphic alternatives. Forms/tables are not required just to create test coverage.

The four Chromium cases also check Dashboard/Administration access readiness,
new text/link contrast and disconnected auth route status/method/cache headers.
The test server explicitly disables authentication, independent of inherited
developer settings. Wait for the streamed access summary to be visible before
screenshots; matching hidden Suspense text is not rendered-state evidence.

Automation is limited: perform the relevant manual accessibility checks as well. Report unexecuted browser, contrast or screen-reader checks as unverified; do not claim full accessibility or infer a pass from a build.

## CI and Maintenance

Web CI uses Node 24, pnpm from the root `packageManager`, a frozen lockfile install, lint, typecheck, Node client tests, build, global formatting and a small Chromium smoke run. Tool telemetry is disabled before installation; no product analytics or cloud-connected steps are included. [Getting started](../development/getting-started.md) provides local and backend Release commands. Dependency updates are grouped weekly and require review.

## Deferred Tests

Add tests with implemented behaviour, not placeholder assertions. Connected authentication still needs authorised live Entra login and browser session/expiry/CSRF evidence; local token and membership checks do not replace these. Clinical workflows need traceability, correction history, validation decisions and failure/override paths. Future FHIR/HL7 and analyser adapters need explicit contract fixtures and reconciliation tests.

The API-owned access store adds backend suites covering digest rules, envelope
encryption, delegated-token and workload-token validation, the internal endpoints
and the BFF client; the Debug and Release backend runs both pass 12 Domain, 9
Application and 195 Integration tests. Startup-rejection tests use a
`StartupRejection` helper because `WebApplicationFactory` can surface
`ObjectDisposedException` instead of the validator's failure in about 3% of
starts (11 of 358 measured). SQL-backed suites for the sign-in transaction
lifecycle, session store, membership grants, migrations and expired-row cleanup run only with
`CLIS_SQL_TESTS=required` and `CLIS_TEST_SQL_CONNECTION` set. They are reported as
skipped (never passed) when off and fail when required but unconfigured. With
the variables unset the default run passes 12 Domain, 9 Application and 245
Integration tests with 42 skipped. With them set against a dedicated Azure SQL
Database test server the whole Integration project passed 287 of 287, none skipped.
The
concurrency tests cover simultaneous claims, completion against cancellation in
both orders, expiry during redemption and previous-session rotation.
Mutation checks (removing the `Pending` condition of the claim, then the
`Claimed` condition of completion) turned the claim-once and
completion-versus-cancellation tests red. Two membership mutations were also
detected: dropping the revocation condition turned the revoked-grant test red,
and ignoring the retention period turned three retention tests red. The
retention tests cover 23 months (kept), 25 months (erased with all events), the
exact boundary and an active grant with old events (kept). Role tests prove the
application role cannot update or delete events and the cleanup role cannot
insert. Azure SQL reports a missing `ALTER` right as error 1088, not 229, so that
one check accepts either.

SQL-provider tests run only against a real SQL Server family database. Do not substitute an EF in-memory provider and claim SQL semantics, transactions or constraints are covered. Testcontainers or a macOS database workaround is not a bootstrap requirement.

Local Bicep compilation proves syntax/type compatibility and template invariants only, not deployability, identity existence, SQL data-plane grants, private-network reachability, regional capacity or cost. Optional local API/Worker container builds must never publish images. Cloud deployment and live integration checks require separate authorisation.
