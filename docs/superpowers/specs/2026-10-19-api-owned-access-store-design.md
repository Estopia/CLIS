# API-Owned Access Store Design

**Status:** Approved by the user on 19 October 2026. Implementation of the local, ungated parts was separately authorised the same day; SQL persistence and membership remain gated.
**Date:** 19 October 2026
**Scope:** Durable browser-session and laboratory-membership storage for the
local Access Completion milestone. Synthetic data only. Early Development; not
for clinical use.

## Decision Summary

Keep OpenID Connect and browser cookies in the Next.js BFF, but make the .NET API
the sole owner of durable access state and SQL Server writes. The BFF calls a
narrow server-to-server access-store contract; it never connects directly to
SQL. The API uses the existing EF Core SQL Server boundary for session,
transaction and membership records. The internal BFF caller uses a distinct
workload identity and policy, separate from the user's delegated `clis.access`
token and from `AzureAd:AllowedClientIds`.

The API stores the user's validated access token encrypted at the application
layer. Only the trusted BFF may request it for server-side forwarding through
the existing central API client. Browser code receives only the existing opaque
session cookie and sanitised status. All state-changing lifecycle operations
are atomic in SQL Server. The runnable system remains disconnected until the
SQL test host, key provider, BFF workload identity, HTTPS callback and connected
identity permissions are separately approved and verified.

This design selects API-owned storage, but leaves the exact managed-identity
host integration and supported SQL Server test-host provisioning as explicit
gates; it does not imply permission to perform either operation.

## Goals

- Replace the test-only `AuthStore` implementation with an API-owned durable
  implementation without exposing SQL access to Next.js.
- Preserve atomic claim, completion, cancellation, expiry and session-rotation
  semantics across multiple API instances.
- Replace deny-all membership only when explicitly configured with current,
  server-owned organisation/laboratory grants.
- Keep default startup and ordinary tests independent of Azure, SQL, Docker and
  credentials. Unavailable storage or identity denies access.
- Minimise stored identity data, encrypt access tokens, enforce retention and
  prevent credentials or identity values from entering logs and browser output.

## Non-Goals

- Entra directory changes, admin consent, user assignment, credential creation,
  Azure resource creation, remote SQL access, deployment or live sign-in.
- Patient, order, specimen, analyser, result, report or FHIR schemas/endpoints.
- A general administration UI, self-service membership grant, refresh-token
  flow, Entra SSO logout, multiple Entra tenants or a generic session framework.
- A memory, filesystem or local-only fallback that can create a runnable
  authenticated identity.

## Current Evidence

- The Next.js BFF has an `AuthStore` contract for transactions and sessions,
  including atomic claim/complete/cancel requirements. Its Map implementation is
  confined to tests; runtime auth routes do not construct a BFF.
- The API validates delegated user tokens and approved `azp` callers. Its
  membership store is deny-all. API authentication and `Persistence:Enabled`
  default to false.
- Infrastructure already references EF Core SQL Server, but
  `ClisDbContext` has no entities or migrations. The repository has no supported
  SQL Server x64 test host agreed for provider and concurrency tests.
- The development BFF registration has only a reserved HTTP localhost callback;
  the protocol source requires an exact HTTPS origin. The registration has no
  credential, consent or approved assignment.

## Architecture And Trust Boundaries

```mermaid
flowchart LR
  Browser -->|opaque Secure HttpOnly cookie| BFF[Next.js BFF]
  BFF -->|workload identity + delegated user token when needed| API[ASP.NET Core API]
  API -->|EF Core; atomic access operations| SQL[(Azure SQL / SQL Server)]
  API -->|unwrap data-encryption key| KMS[Approved key-management service]
  BFF -->|server-side Authorization bearer| API
```

The BFF remains the OIDC client and sole browser session-cookie issuer. Its
server-only `AuthStore` adapter becomes an HTTP client for dedicated API access
operations. No browser route calls those operations directly. The API validates
the workload caller under a dedicated service policy; this policy must not
accept an arbitrary user `azp`, an ID token, or a caller-supplied tenant,
object, organisation or laboratory as proof of authority.

The service policy uses a distinct bearer-token validation scheme for the BFF
workload identity and a dedicated API application permission. For sign-in
completion, the BFF sends the delegated user access token only in the protected
server-to-server request body; the API independently validates it with the
existing delegated-user scheme before deriving `(tid, oid)`. Other access-store
operations require only the workload identity and an opaque transaction/session
digest. The workload token never substitutes for a user token, and the user
token never authorises internal store operations by itself. The API
application permission and assignment are not present today and require
separate approval before connected use.

For operations based on a user login, the API also validates the delegated user
access token against its existing exact tenant, issuer, audience, scope and
approved BFF client rules. It derives `(tid, oid)` from that validated token;
the BFF cannot choose or override the identity. The BFF workload identity is
separate from this user identity. The concrete credential acquisition adapter
is hosting-specific and must use an approved managed workload identity; no
client secret or private key is placed in source or a committed environment
file. Until the hosted identity and service permission are approved, the
production adapter is not enabled.

The API is the only component with database write permission. Next.js has no
SQL driver, connection string, SQL binding or database network permission. The
API service role is least-privilege and scoped to the access schema; schema
migrations run only through an explicit controlled process, never at startup.
The SQL Server endpoint is private in any hosted environment.

## API Contracts

Add an internal access contract in `Clis.Contracts` and implementation in
`Clis.Application`/`Clis.Infrastructure`; keep Domain free of SQL, HTTP and
identity-provider dependencies. Use a dedicated versioned route group such as
`/internal/v1/access/`. All operations require the BFF workload policy and
HTTPS. Session operations that act for a user additionally require a validated
delegated token as specified below. Routes may be mapped unconditionally but
are never anonymous. Default configuration rejects BFF calls without opening
SQL, Azure or key-service connections. When access persistence is explicitly
enabled, missing required startup configuration fails startup; a dependency
that becomes unavailable at runtime returns unavailable for session operations
and denies membership checks.

The contract supports only the operations needed by the BFF. Every lookup is
keyed by a validated digest; there is no list/export operation. Authentication
requirements and identity scope are explicit per operation:

| Operation                   | Required behaviour                                                                                                                                                                                                                                                                                                                                                                                                                                                                               |
| --------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| Create sign-in transaction  | Accept a BFF-generated opaque handle digest, state, nonce, PKCE verifier and fixed expiry; store only server-side and return no identity data.                                                                                                                                                                                                                                                                                                                                                   |
| Claim transaction           | Atomically claim exactly once while retaining cancellability; replay returns no transaction payload.                                                                                                                                                                                                                                                                                                                                                                                             |
| Complete sign-in            | The BFF generates a new random 256-bit session handle and sends only its SHA-256 digest, the transaction digest and the delegated user token. The API validates claimed/unexpired/not-cancelled state and derives the subject from the validated user token; atomically encrypt/store the access token, create the session keyed by the supplied digest, revoke the previous session and link the transaction to the new session. Return success only after commit; never return the raw handle. |
| Cancel sign-in              | Atomically cancel a pending or claimed transaction and revoke any session already committed by that transaction.                                                                                                                                                                                                                                                                                                                                                                                 |
| Read session                | For the trusted BFF only, return the access token over authenticated TLS after controlled decryption, and only for a non-revoked, unexpired session. Never return it to a browser response or log it.                                                                                                                                                                                                                                                                                            |
| Delete session              | Revoke and remove the session token and identity fields. Retain only the minimal cancellation linkage until its transaction/session expiry.                                                                                                                                                                                                                                                                                                                                                      |
| Check laboratory permission | For each API request, check the current active grant scoped by `(tid, oid, organisationId, laboratoryId, permission)`; no cache may outlive the request.                                                                                                                                                                                                                                                                                                                                         |

Create, claim and cancel require only the BFF workload identity and the exact
transaction digest. Claim returns decrypted short-lived transaction secrets
only to that authenticated workload. Complete requires both identities: the
BFF workload token in `Authorization` and the delegated user access token in
the protected request body; the API validates each independently. The BFF
keeps the corresponding raw session handle in server memory and sets it in the
Secure/HttpOnly cookie only after the API confirms commit. The raw handle is
never sent to or returned by the API. Read and delete session require the
workload identity and exact session digest; those
operations are not direct browser API calls. The laboratory check is not a
BFF store endpoint: it runs inside each protected API request, uses that
request's validated delegated user identity and route scope, then queries the
current grant. The API never accepts a workload token as a user identity or a
browser-selected organisation/laboratory as a grant.

Keep the existing TypeScript method surface behind an `AccessStoreClient` so
the OIDC protocol engine does not know SQL or the API transport. The client
accepts an injected HTTP transport for offline tests and uses the central API
client for real requests. It must constrain paths to the configured same API
origin, avoid redirects, omit browser credentials, attach workload
authentication server-side and never expose raw response bodies in errors.

## Durable Model And Atomicity

The API-owned access schema contains only the data required for authentication
and explicit laboratory grants:

- **Sign-in transaction:** digest of the opaque transaction handle, encrypted
  state/nonce/PKCE verifier, creation/expiry timestamps, lifecycle status and
  optional committed-session key. Do not persist the authorisation code.
- **Session:** digest of the opaque browser handle, validated tenant/object
  identifiers, encrypted delegated access token, creation/expiry/revocation
  timestamps and encryption-key version. Do not persist refresh tokens, email,
  display name or patient information.
- **Membership grant:** current tenant/object subject, organisation,
  laboratory, permission and validity state. No login claim or browser
  selection creates a grant.
- **Membership grant event:** append-only grant/revocation action, grant ID,
  UTC timestamp, attributable operator/service subject, reason/approval
  reference and correlation ID. Write the event and current grant state in one
  transaction. The application database role cannot update/delete events; a
  separately controlled retention process may remove them only after its
  approved expiry. No self-grant endpoint exists.

All timestamps are UTC and indexed for expiry cleanup. Unique constraints
prevent duplicate transaction/session digests. Validate GUIDs and require the
configured tenant. Store state/nonce/verifier only until completion or the
five-minute transaction expiry. On completion, delete those secrets while
retaining a minimal transaction-to-session cancellation link only until the
session expires. Sessions have an absolute lifetime no longer than the access
token lifetime or fifteen minutes, whichever is shorter. Refresh is out of
scope.

The transaction lifecycle is `Pending -> Claimed -> Completed`, with
`Pending -> Cancelled`, `Claimed -> Cancelled`, and either non-terminal state
able to expire. `Completed -> Cancelled` revokes the linked session. A claim is
granted once; a repeated claim returns no secrets and a safe conflict/invalid
session result. Cancellation is idempotent for an already-cancelled, expired or
unknown digest and never discloses whether a transaction existed. A completed
transaction retains only its cancellation link until the session expires.
Completion and cancellation serialize on the transaction row: if cancellation
wins, completion cannot create a session; if completion commits first,
cancellation revokes that session. A response already in flight may still set a
now-revoked cookie, but every subsequent session read rejects it. Never treat
the stale cookie as an authenticated session.

A repeated claim or completion returns a generic conflict/invalid-session
result and never returns a new session cookie. The BFF does not retry OIDC code
redemption or completion after an uncertain response. It cancels by the retained
transaction digest; if cancellation is confirmed, it clears the binding cookie
and reports the safe callback failure. If cancellation is unavailable, it
retains the binding cookie and returns unavailable so cancellation can be
retried. This covers a first completion that committed but whose response was
lost: cancellation revokes its linked session before callback cleanup succeeds.

Implement `claimTransaction`, `completeSignIn` and `cancelSignIn` as explicit
EF Core SQL Server transactions with conditional updates/locking that are safe
across independent API processes. `completeSignIn` must fail if the transaction
was cancelled, already completed or expired while token redemption was in
flight. Cancellation after completion must revoke the linked session, covering
a delayed response whose cookie has not reached the browser. Reauthentication
revokes the prior session in the same transaction as the new session commit.
Do not claim these guarantees based on EF InMemory or a process-local lock.

Membership checks read current grant state from SQL on every protected API
request. Missing, disabled, revoked, expired, cross-tenant, cross-organisation,
cross-laboratory or unavailable membership denies access. The user may select a
laboratory in the UI, but only an existing server-owned grant authorises it.
Membership grants are provisioned through an explicit, audited operator process;
no self-grant endpoint is included.

## Encryption, Retention And Diagnostics

Store delegated access tokens with application-layer authenticated encryption
(AES-256-GCM) using envelope encryption. Encrypt transaction state, nonce and
PKCE verifier with the same at-rest protection. Use a fresh data-encryption key
per session/transaction record, wrapped by an approved key-management service;
persist ciphertext, nonce, authentication tag, wrapped key and key version
only. Bind ciphertext to its table, record digest and schema version as
authenticated additional data. Keep the key-encryption key outside SQL and
outside the repository. Restrict unwrap permission to the API workload and
record key-management access events without token or subject values. The exact
key provider and hosting binding must be selected before enabling real sessions.

Force TLS 1.2 or later for BFF-to-API and API-to-database traffic. Do not log
request/response bodies, cookies, authorisation headers, tokens, connection
strings, state, nonce, PKCE verifier or raw callback query strings. Use bounded
correlation IDs that are not derived from identity. Generic failures return
stable safe status codes and no infrastructure details.

Delete transaction secrets on completion or at five minutes. Remove encrypted
access tokens and identity fields on session revocation or expiry. Expired
session and cancellation-link rows are removed by a bounded, cancellation-aware
Worker cleanup operation, explicitly enabled only with persistence; default
Worker startup stays idle. Record retention expiry at creation. Membership
revocation is retained as an immutable attributable event; do not silently
delete or overwrite grant history. No retention duration is selected here.
Before implementing persistent membership grants or their audit cleanup,
approve the processing purpose, legal basis and a concrete retention schedule.
Until then, the runnable membership provider remains deny-all and only
synthetic test fixtures may exercise grant/event records. No real identity is
processed until purpose, legal basis, retention, privacy/security review and
the relevant records are approved.

## Configuration And Failure Behaviour

- Default `AzureAd:Enabled=false` and `Persistence:Enabled=false` remain
  unchanged. Default tests and startup make no SQL, Azure, key-management or
  identity-discovery calls.
- Enabling the BFF protocol flag alone continues to return unavailable. The API
  fails startup if an explicitly enabled access store lacks SQL, encryption or
  workload-identity configuration; it never falls back to the deny-all test
  store as if login succeeded.
- SQL timeout, deadlock exhaustion, key unwrap failure, workload token failure,
  or uncertain transaction outcome returns unavailable and never issues a
  browser session cookie. The BFF retains the binding and attempts transaction
  cancellation; the API's transaction-to-session link lets cancellation revoke
  a session even if its commit succeeded before the response was lost. Expiry
  cleanup reclaims an unreturned session if cancellation cannot be confirmed.
  Membership store failure returns denial. Do not retry a completed OIDC code
  redemption unless the transaction state makes replay impossible.
- A failed callback cancels the transaction before clearing its cookie. If
  cancellation cannot be confirmed, return HTTP 503 and retain the cookie for
  retry. Clear it only after cancellation is confirmed. Starting a replacement
  login cancels the prior bound attempt before replacing that cookie.
- The API continues to reject unauthenticated access by default and keeps only
  the already-approved public non-sensitive bootstrap endpoints anonymous.
  Internal storage routes are never included in the anonymous allow-list.

## Verification And Release Gates

1. Agree and provision an approved SQL Server x64 integration-test host before
   implementing provider code. It may be a dedicated local/CI SQL Server test
   service, but not EF InMemory, a production database, Azure-connected test
   account or an unapproved remote instance. Keep Docker optional for normal
   startup.
2. Add SQL-backed integration tests for simultaneous claims, completion versus
   cancellation in both orders, duplicate callback, expiry during redemption,
   previous-session rotation, transaction rollback, token ciphertext at rest,
   key unavailability, session deletion, current membership, revocation and
   cross-tenant/organisation/laboratory denial. Run concurrent tests against
   separate API instances sharing SQL.
3. Add API tests proving a user token cannot invoke BFF-only operations, an
   unapproved workload cannot invoke them, delegated identity is derived from
   the validated token, and internal routes remain inaccessible without both
   required identities. Test rate limits and safe diagnostics.
4. Add BFF client tests with controlled transport for every operation, malformed
   or unavailable API responses, strict origin/redirect handling and zero
   token/body logging. Keep synthetic key/identity fixtures in test assemblies.
5. Keep the aggregate local checks cloud-free. Verify Default startup with Azure,
   SQL, Docker and credentials absent; explicitly enabled integration tests fail
   closed when dependencies are absent.
6. Before live sign-in, separately approve local HTTPS and the exact Entra
   redirect change; configure the API workload identity, app permission/consent,
   assignment and private key provider; verify production/proxy callback-query
   redaction and rate limits; complete privacy/security review; and demonstrate
   real login, API token forwarding and membership denial/revocation. None of
   these steps is authorised by this design approval.

## Consequences And Alternatives

This gives session, cancellation and membership state one transactional owner,
one SQL provider and one audit boundary. It keeps SQL credentials and token
decryption keys out of Next.js. It adds a narrowly authenticated internal API
contract and makes availability of the API, SQL Server, workload identity and
key service part of connected sign-in readiness. A failure in any of those
dependencies denies access by design.

The alternative of direct Node.js and EF Core connections to a shared SQL
database was not selected because it splits schema/write ownership, duplicates
provider/concurrency logic and makes token encryption policy less consistent.
Redis plus SQL was not selected because it separates session and membership
state and introduces cross-store cancellation/retention coordination. No
additional cache or local durable fallback is proposed.

## Approval Boundary

This document records the user-approved direction for review. It does not change
the accepted ADR, implementation, database schema, identity registrations,
permissions, credentials or cloud resources. The user must review and approve
this spec before an implementation plan is written. Approval of this spec or
the later plan is not permission to implement; implementation requires a
separate explicit user authorisation after plan review. SQL test-host
provisioning, private workload credentials, Entra permission/redirect changes
and live verification require their own explicit approvals.

References: [ADR-0007: Identity and Laboratory Access](../../architecture/decisions/ADR-0007-identity-and-tenancy.md),
[First Result plan](../plans/2026-10-18-first-result.md),
[Test strategy](../../testing/strategy.md),
[Getting started](../../development/getting-started.md).
