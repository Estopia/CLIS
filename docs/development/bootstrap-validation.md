# Bootstrap Validation

**Date:** 18 October 2026. **Platform:** macOS arm64. **Scope:** engineering bootstrap only; synthetic data, not for clinical use.

## Installed Versions

| Tool / Library              | Version Used                                         |
| --------------------------- | ---------------------------------------------------- |
| Node.js                     | 24.20.0, selected from an existing installation      |
| pnpm                        | 12.3.4                                               |
| Next.js                     | 16.4.2                                               |
| React / React DOM           | 19.3.1                                               |
| Carbon React / Icons        | 1.118.0 / 11.90.0                                    |
| Sass                        | 1.105.2                                              |
| Playwright                  | 1.64.1, Chromium smoke tests                         |
| .NET SDK                    | 10.0.402, repository-local `.tools/dotnet`           |
| .NET / ASP.NET Core runtime | 10.0.13; projects target `net10.0`                   |
| Bicep                       | 0.48.1, integrity-verified repository-local compiler |

Lockfiles record resolved frontend and NuGet dependencies. The SDK/compiler installations and generated outputs are ignored, not source dependencies committed to Git.

## Executed Checks

| Check                                                                        | Result                                                              |
| ---------------------------------------------------------------------------- | ------------------------------------------------------------------- |
| `pnpm install --frozen-lockfile`                                             | PASS with explicit pnpm 12 build approvals                          |
| `pnpm lint` / app-local ESLint                                               | PASS                                                                |
| `pnpm typecheck` / app-local typecheck                                       | PASS                                                                |
| `pnpm web:test`                                                              | PASS, 12 tests                                                      |
| `pnpm build` / app-local production build                                    | PASS, all 15 module routes generated                                |
| `pnpm web:smoke`                                                             | PASS, 3 Chromium tests                                              |
| `dotnet restore backend/CLIS.sln --locked-mode`                              | PASS                                                                |
| `dotnet build backend/CLIS.sln --no-restore`                                 | PASS                                                                |
| `dotnet test backend/CLIS.sln --no-build --no-restore`                       | PASS, 46 tests                                                      |
| Release build/test with locked dependencies                                  | PASS, 46 tests                                                      |
| `dotnet format whitespace backend/CLIS.sln --verify-no-changes --no-restore` | PASS                                                                |
| `pnpm infra:build`                                                           | PASS, main + 10 modules + 4 parameter files and security invariants |
| `node scripts/infra-build.mjs --format-check`                                | PASS, all 15 Bicep sources                                          |
| `node --test infrastructure/tests/invariants.test.mjs`                       | PASS, 30 tests                                                      |
| Infrastructure CI coverage gate                                              | PASS, above its 80% thresholds                                      |
| `pnpm format:check`                                                          | PASS; original PRD excluded                                         |
| Fresh aggregate `pnpm check` after Bicep mitigation                          | PASS; browser smoke rerun separately, 3 passed                      |
| Local documentation links                                                    | PASS                                                                |
| Editor diagnostics                                                           | No errors reported                                                  |
| Standalone API process                                                       | PASS, liveness and exact System metadata response                   |
| Standalone Worker process                                                    | PASS, readiness and graceful cancellation                           |
| Standalone simulator                                                         | PASS, exact ready output and `--help`, zero exit                    |

The API and Worker startup checks used ephemeral loopback ports/processes and explicitly disabled persistence, telemetry and messaging. Owned smoke-test processes were stopped. The web development server is a separate local convenience, not a deployment.

## Browser And Accessibility Evidence

The small shell suite verifies every route/title/heading, one main landmark, active navigation, no nested anchors, desktop layout and 320px reflow. It exercises skip-link focus, keyboard menu activation/dismissal, focus restoration and hidden-navigation tab stops. It checks primary/secondary/header text contrast, focus contrast, locally loaded IBM Plex fonts and absence of external browser requests or console/hydration errors.

Desktop, mobile and forced-colours screenshots were reviewed. A reproduced forced-colours hover defect was fixed and covered by assertions after Escape dismissal. The optional FHIR audience was also corrected to the workspace-plus-service endpoint and covered by an infrastructure regression.

There are no forms, clinical tables or interactive grids in the bootstrap to claim as tested. Screen-reader testing, physical scanner/print testing and clinical-usability assessment were not performed. Automated checks and screenshots are not a claim of full accessibility or clinical safety.

## Known Limits

- Carbon's current Sass dependencies emit upstream `if()` deprecation warnings with Sass 1.105.2. Production compilation passes; vendor files and warning settings were not modified to hide them.
- The standalone Bicep compiler intermittently crashed natively on this Apple Silicon host, including a repeated aggregate check. Bicep 0.48.1 publishes compressed ReadyToRun assemblies, matching the failure class documented in [dotnet/runtime#123324](https://github.com/dotnet/runtime/issues/123324). The wrapper now sets `DOTNET_ReadyToRun=0` only for macOS arm64 compiler child processes. Full compilation, native formatting and all 30 infrastructure tests passed afterwards. This is a tooling mitigation, not proof of a template defect or a general runtime fix; Linux execution is unchanged and failures are never retried or suppressed.
- Container builds were **not run**: the existing Docker client configuration outside the repository is invalid. It was left unchanged. Dockerfiles have been statically reviewed, not proven by an image build.
- GitHub-hosted workflows have not been executed. Their local command sequences were exercised where supported; Linux runner behaviour and remote action execution remain unverified.
- Bicep compilation cannot verify resource-name availability, regional capacity, permissions, network connectivity, role propagation, image availability or Azure deployment success. No live validation was attempted.
- SQL schema, clinical rules, real analyser protocols, messaging, reports and FHIR synchronisation remain unimplemented. Subsequent local access-control work is recorded below, not implied by the original 46-test bootstrap result.

The existing PRD was not edited and the existing root Git repository was reused.
The user explicitly authorised commits on 19 October 2026. Source-only commits
exclude local tools, generated outputs, populated environment files and secrets.
No new branch, worktree or licence was created.

**No Azure resources were created or modified.**

## Next Work

The user subsequently authorised local programming under [CLIS Milestone 1: First Result](../superpowers/plans/2026-10-18-first-result.md). Task 1's offline access-control foundation is implemented; its live-login/browser-session/persistent-membership gates are not complete. [ADR-0007](../architecture/decisions/ADR-0007-identity-and-tenancy.md) records the decisions. The final aggregate `pnpm check` passes; the backend passes **83 tests in both Debug and Release**, including **37 new access cases**, with locked restore. Native .NET/Bicep formatting and all 30 infrastructure tests pass; infrastructure coverage is 98.02% lines, 98.80% branches and 100% functions. A focused security review found no blocking issue; its default-scope and diagnostic-privacy test suggestions were added and passed. Authentication remains disabled by default and the runnable membership provider denies all access. No business API, database schema, Azure operation or real tenant login was introduced.

## Continuation On 19 October 2026

The verified initial foundation was committed as `8609bef` following the user's
explicit request. The original PRD and its intentional Markdown line breaks were
preserved. The pre-commit browser suite passed all 3 cases and all 15 Bicep sources
compiled; one wrapper-formatting difference was corrected with the pinned
formatter and checked again.

The next local increment requires an explicit approved calling-application list
and validates each signed v2 `azp` claim. Five new negative cases first reproduced
accepted unapproved/missing/malformed callers; all caller cases pass after the
change. The backend now passes **94 tests in Debug and Release**, including
**47 access cases**, after locked restore. Review identified an inherited caller
list affecting the default-options test; this was reproduced, isolated in the
base fixture and covered by a regression. All 53 focused access/configuration
cases also pass with a synthetic inherited caller value. The follow-up review
found no remaining issue. No dependency or database change was needed.
Authentication stays disabled, membership stays deny-all, and the live
Entra/session/persistence gates remain open. No Azure resources were created or
modified.

## Authorised Azure Setup On 19 October 2026

The preceding no-Azure statements describe the historical local-only runs. The
user subsequently authorised Azure CLI login and minimal development Entra setup.
No Azure infrastructure was deployed during this continuation.

- Installed Azure CLI 2.91.0 through Homebrew. Its dependencies updated
  `ca-certificates` and installed/linked OpenSSL 4; existing third-party tap trust
  and Docker configuration were not changed.
- Completed browser-based operator sign-in using the separate
  `AZURE_CONFIG_DIR="$HOME/.azure-clis"` profile with CLI telemetry and file
  logging disabled. AzureCloud and the sole enabled/default subscription were
  verified without recording real identifiers in the repository.
- Created and read back `CLIS Development API` and `CLIS Development Web BFF`,
  following [ADR-0007](../architecture/decisions/ADR-0007-identity-and-tenancy.md).
  Verified single-tenant configuration, v2 API tokens, the admin-consent
  `clis.access` scope, the exact BFF permission reference and one local web
  callback. Public/implicit flows and SPA/native redirects are absent.
- Created both enterprise applications with sign-in disabled and explicit
  assignment required; verified operator ownership. A final read-only audit found
  zero credentials, delegated consent grants, user/app-role assignments or
  pre-authorised clients. No directory-wide permission or Azure RBAC grant was
  added, and no real patient data was used.
- Generated `development-context.json` inside the private profile, outside Git,
  with owner-only file permissions. It holds the generated identity references
  for later authorised work, not a client secret or an enabled runtime
  configuration. Never print its contents or copy populated values into source,
  documentation, tests or diagnostic logs. The profile itself contains sensitive
  operator authentication state and must not be committed or shared.
- A read-only subscription permissions request succeeded. This proves management
  API access, not deployment, resource availability or service data-plane access.

The callback is reserved, not implemented. Client authentication, admin consent,
approved assignments, browser sessions, live-token verification and persistent
audited membership remain open gates. API authentication is still disabled by
default, membership still denies all access, and no clinical API was introduced.
No frontend/backend regression suite was rerun for this directory-only change;
the earlier 94-test Debug/Release results remain historical evidence.

## Local Access And Frontend Increment On 19 October 2026

Implemented a server-only OIDC protocol/store contract and Next.js auth route
adapter, using pinned `openid-client` 6.8.8 and `server-only` 0.0.1. Runtime routes
remain disabled or unavailable: no durable store, private client credential,
API forwarding or persistent membership is connected. No Azure calls, directory
changes, database/clinical schema or business endpoint were introduced.

- Web library tests: **44 passed**, including 32 auth cases using a synthetic
  issuer with ephemeral signing keys and no external network fallback.
- TypeScript and ESLint: **passed**. Production build and **4 Chromium tests**
  passed, covering all 15 routes and disconnected auth response behaviour.
- Review identified an in-flight callback/logout race. A deterministic paused
  redemption test reproduced it before the atomic claim/complete/cancel store
  contract fixed it. Both logout orderings and expiry during redemption pass.
  Follow-up review reproduced a duplicate-callback cleanup race through the
  handler and engine; cancellation now precedes cookie deletion/replacement,
  and failed cancellation retains the binding instead of reporting success.
- Response-boundary tests cover 303 redirects, secure host-only cookie
  serialisation, callback cleanup and sanitised status/error JSON.
- Dashboard replaces prominent clinical zero counters with local access status
  and genuine module links. Administration lists incomplete access prerequisites;
  neither view claims live directory or laboratory readiness.
- Reviewed desktop, 320px and forced-colours captures after waiting for visible
  streamed content. Existing keyboard/skip/menu checks and measured contrast
  pass. Screen-reader, clinical usability and live identity remain unverified.

The initial build exposed an unsupported route `runtime` export under Cache
Components; the redundant export was removed and production compilation passed.
Existing upstream Carbon Sass warnings remain visible. The HTTP localhost
directory callback still differs from the source's required HTTPS origin;
certificate/redirect approval, durable encrypted storage, log redaction, private
client authentication, bounded login rates, API forwarding and audited membership
remain explicit gates. Task 1 is still partial; no later clinical task is started.
Final verification used Node 24.20.0 with telemetry opt-outs. Frozen installation
and the full `pnpm check` passed: lint, TypeScript, 44 web tests, production build,
94 backend Debug tests, all 15 local Bicep compilation targets, structured
infrastructure invariants and repository formatting. `pnpm web:smoke` then passed
all four Chromium cases. Backend and infrastructure source are unchanged; Release,
SQL-provider, container and live identity checks were not rerun. Compilation is
not deployment validation. The original PRD remains unchanged.

## API-Owned Access Store Increment On 19 October 2026

Plan Tasks 1-6 and a hardening pass were implemented locally, followed by Task 7
(SQL store and migration) and Task 9 (expired-row cleanup) after a dedicated
Azure SQL Database test server was provisioned. Task 8 (membership) was added
on 20 October 2026 after the retention decision (see the last section). The table below is the verification of
Tasks 1-6 from the committed tree at that time; Tasks 7 and 9 are recorded in the
next section. Final verification used Node
24.20.0 with telemetry opt-outs, from the committed tree:

| Check                                          | Result                                   |
| ---------------------------------------------- | ---------------------------------------- |
| `pnpm install --frozen-lockfile`               | exit 0                                   |
| `pnpm backend:restore --locked-mode`           | exit 0                                   |
| `pnpm check`                                   | exit 0; 58 web tests, 12 + 9 + 195 Debug |
| `pnpm web:smoke`                               | 4 Chromium tests passed                  |
| Release build and test (locked, `--no-build`)  | exit 0; 12 + 9 + 195 passed              |
| `git diff --check`, PRD `git diff --exit-code` | exit 0                                   |
| SQL-backed, live identity, container checks    | not run (not implemented or gated)       |

A first full `pnpm check` failed with two `ObjectDisposedException` results in
startup-rejection tests. The validator itself threw the expected exception in all
358 measured starts; the deferred host surfaced a disposed provider in 11 of
them. The tests now assert on the validator's recorded failure. A mutation check
(validation disabled) turned 10 of 31 workload tests red, and 15 consecutive
full Integration runs passed. No Azure, SQL, Docker or network call was made.

A read-only security review of the whole increment found no Critical issue. It
led to per-operation-class rate limits with `Retry-After`, server-side HTTPS
enforcement, a 32 KB body limit, type-name-only 503 logging, purpose validation
for encryption and a workload/`AzureAd:ClientId` overlap check; the final counts
above include these. **Deferred on purpose:** startup failure when the enabled
store has no real provider (belongs to Task 7), signing-key refresh on a key
miss, a client request timeout (an uncertain completion must then be cancelled,
never retried) and edge-level limits for unauthenticated floods. The review was
static and is not a certification.

## SQL Store, Cleanup And Azure Dev Environment On 20 October 2026

With explicit permission for Azure, a development resource group was created in
`germanywestcentral` (`westeurope` refused new customers for this subscription)
from the repository Bicep templates after a clean `what-if`. SQL (Entra-only,
public access off), Key Vault (RBAC, purge protection), Storage (no shared key,
no public blobs), Service Bus (no local auth), the container registry (no admin
user, no anonymous pull), monitoring with a 1 GB daily cap and the managed
identities deployed and were read back against the template settings. A monthly
budget alerts at 80% and 100%. **The Container Apps environment failed twice**
(capacity error, then a provisioning timeout) and was deleted; no apps ran at that
point. This was resolved on 21 October 2026 (see the last section).

A separate Azure SQL Database server (Entra-only, one operator firewall rule)
holds only synthetic test databases. The operator's public address is dynamic, so
the rule is refreshed by a private helper before each run.

| Check                                        | Result                                           |
| -------------------------------------------- | ------------------------------------------------ |
| SQL store suite, three consecutive runs      | 17 of 17 each                                    |
| Cleanup SQL tests, two consecutive runs      | 4 of 4 each                                      |
| Mutation: claim without `Pending`            | claim-once test red (3 failed)                   |
| Mutation: completion without `Claimed`       | 4 tests red, incl. completion-vs-cancel          |
| Full Integration project, SQL variables set  | 257 of 257, none skipped, after the hardening    |
| Default run, SQL variables unset             | 12 + 9 + 231 passed, 26 skipped, none failed     |
| Locked restore, whitespace format, leak scan | clean; test server held only `master` afterwards |

Two early attempts to run the SQL suite failed for a test-environment reason: the
address the server saw had changed and no longer matched its firewall rule. One
mutation check was invalid because a line-number edit missed its target, so it
was repeated with a pattern match and a one-line diff before running. A hardening
round then added separate database roles, subject binding in the session
ciphertext and a Worker without key-wrapper access. It passed the full SQL run
above, which was one run, not repeated three times.

Not verified: a classic SQL Server (the test server is Azure SQL Database),
assignment of the roles to a deployed identity, any live sign-in, and the
container apps.

## SQL Membership Store On 20 October 2026

Task 8 followed the retention decision recorded in
[ADR-0007](../architecture/decisions/ADR-0007-identity-and-tenancy.md), which is
provisional and needs data protection officer or legal confirmation before any
real identity is processed. Verified from the working tree before the commit,
against the synthetic-only Azure SQL Database test server.

| Check                                                 | Result                                       |
| ----------------------------------------------------- | -------------------------------------------- |
| Default run, SQL variables unset                      | 12 + 9 + 245 passed, 42 skipped, none failed |
| Full Integration project, SQL variables set           | 287 of 287, none skipped                     |
| New membership, cleanup and migration classes         | 50 of 50 on a second consecutive run         |
| Mutation: revocation condition removed                | revoked-grant test red (1 of 12)             |
| Mutation: retention period ignored in the cutoff      | three retention tests red                    |
| Locked restore, whitespace format, `git diff --check` | clean                                        |
| Test server after each run                            | held only `master`                           |

The first full SQL run failed one test: the role test expected SQL error 229 for
`ALTER TABLE` without the right, but Azure SQL answered 1088. The permission
matrix itself was correct, so the test now accepts either number for that one
statement and keeps 229 for all data changes. Not verified: a classic SQL Server,
assignment of the roles to a deployed identity, a key wrapper against a real vault
(a wrapper was added later, see the last section) and any
live sign-in.

## Container Apps In France Central On 21 October 2026

The Container Apps environment could not be created in `germanywestcentral`, even
as an empty probe with no logging, so the cause is regional capacity and not the
template. Empty probes succeeded in Sweden Central, North Europe, France Central,
Spain Central, Italy North and Poland Central; the Workload Profile variant that
the template uses was confirmed in France Central and Sweden Central. A new
`appsLocation` parameter places only the environment and the two apps in
`francecentral`, nearest to the main region. Everything else stays in
`germanywestcentral`, so the resource names are unchanged and the `what-if` showed
only four creations and no deletions. Both regions are in the EU. The probe
resource group was deleted afterwards.

The API and Worker images were built by ACR cloud build from a clean export of
commit `99d28c9`, not from the working tree, and tagged with that hash. After the
deployment both apps report `Healthy` and `Running`, pull their images with their
managed identities, and the logs show the API listening on port 8080 and the
Worker ready. The API has no external ingress, so no request was sent to it from
outside. Persistence, observability and messaging are disabled in the app
settings, and no database role is assigned to either identity. The apps are
therefore a running bootstrap, not a connected system. Not verified: reaching the
API's `/health` endpoint from inside the environment beyond the platform's own
probes, cross-region latency to the main region, and any behaviour with real
configuration.

## Key Vault Wrapper And Full Verification On 21 October 2026

A Key Vault key wrapper that had been written but not verified was reviewed,
extended (user-assigned managed identity, the `Dev` environment and the EU regions
of this environment) and committed. Its behaviour is described in
[ADR-0007](../architecture/decisions/ADR-0007-identity-and-tenancy.md). The tests
use a synthetic cryptography client and make no network call.

| Check                                          | Result                                                                  |
| ---------------------------------------------- | ----------------------------------------------------------------------- |
| `pnpm install --frozen-lockfile`, `pnpm check` | exit 0 (lint, types, web tests, build, backend, infrastructure, format) |
| `pnpm web:smoke`                               | 4 Chromium tests passed                                                 |
| Default backend run, Debug and Release         | 12 + 9 + 301 passed, 42 skipped, none failed                            |
| Full Integration project, SQL variables set    | 343 of 343, none skipped                                                |
| Test server afterwards                         | held only `master`                                                      |

An attempt to add the wrapping key and a key-scoped role for the API identity to
the templates was abandoned. The `what-if` failed with `ForbiddenByConnection`
because the vault refuses data-plane access with public access disabled and no
bypass, and the resource group has no private network. The template, the
infrastructure checks (which allow only registry pull grants and a one-resource
vault) and the deployment were left unchanged, so no key exists and the API
identity has no key access.

Not verified or not done at that time (superseded by the section below, except
live Entra sign-in, its app registrations and legal confirmation): a key in a
vault and a real wrap and unwrap against it, private networking, SQL roles for the
deployed identities, a classic SQL Server (which does not exist as a target) and
data protection officer or legal confirmation of the retention schedule.

## Private Connectivity, Key And SQL Roles On 21 October 2026

The owner approved private connectivity and the 24-month retention schedule, and
confirmed that Azure SQL Database is the only database target. The `network`
module adds one virtual network in `francecentral`, two private DNS zones and
private endpoints for the Key Vault and the main SQL server. The Container Apps
environment was recreated inside it, internal only (the setting cannot be changed
on an existing environment). Key Vault and SQL still have public access disabled.

| Check                                                    | Result                                                                  |
| -------------------------------------------------------- | ----------------------------------------------------------------------- |
| `pnpm infra:build` with the new module and invariants    | exit 0; 11 modules, 34 standalone resources                             |
| `what-if` before the deployment                          | only the network resources created, no deletions                        |
| Private endpoint connections                             | both `Approved`; environment internal                                   |
| Vault and SQL names inside the environment               | both resolve to private addresses; TCP 443 and 1433 succeed             |
| API identity: wrap then unwrap a random 256-bit key      | round trip equal, `RSA-OAEP-256`, through Private Link                  |
| Worker identity: wrap                                    | refused                                                                 |
| Main database migrations                                 | 2 applied; 4 `access` tables present                                    |
| API identity rights in SQL (select/insert/update/delete) | sessions 1110, membership events 1100, no ALTER                         |
| Worker identity rights in SQL                            | sessions 1001, membership events 1001, no ALTER                         |
| Vault and SQL after each maintenance window              | public access `Disabled`, no firewall or IP rule, no operator role left |

The vault refuses even Azure resource API calls while public access is off, so the
wrapping key and the database migration were done in two short scripted
maintenance windows (a temporary operator role or firewall rule, then removed and
checked). The in-network proof used a one-off Container Apps job with the real
identities and was deleted afterwards. Three attempts of that script failed on my
own mistakes before the final run: an argument the CLI read as an option, a
missing `awk`, and a login flag that is no longer supported. The first successful
TCP connection alone proved nothing, because it would also succeed against a
public address; the name resolution to private addresses is the real evidence.

Not done and still gated: enabling the Key Vault wrapper or the access store in
the apps, which needs live Entra authentication, real app registrations and
explicit workload client IDs. The apps run in bootstrap mode with persistence
off. Egress is the platform default and unrestricted, and cost over a full month
has not been observed.
