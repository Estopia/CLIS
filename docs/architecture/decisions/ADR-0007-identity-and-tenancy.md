# ADR-0007: Identity And Laboratory Access

**Status:** Accepted for the local API and BFF protocol foundations. Connected identity, durable browser sessions and persistent membership remain gated.

## Context

The user authorised continued local programming after bootstrap validation. Task 1
of First Result needs an identity boundary before business APIs. Azure/Entra
operations remain separately permission-gated. Default startup must stay
disconnected; no synthetic identity may become a runnable login bypass.

## Decision

- Begin with one explicitly configured organisational Entra tenant, not
  `common`, `organisations` or consumer accounts. Entra tenant and laboratory
  organisation are different concepts: one tenant may contain several
  organisations/laboratories. Multi-directory onboarding requires a later ADR.
- Use Microsoft's ASP.NET Core JWT bearer handler for API validation. Accept only
  signed RS256 v2 tokens for the exact configured API client ID/audience and
  tenant-specific HTTPS issuer. Validate expiry/not-before with 30 seconds of
  clock skew, non-empty `oid`, matching `tid`, and the delegated `clis.access`
  scope. An ID token or an application role alone does not grant user access.
- Require an explicit, non-empty `AzureAd:AllowedClientIds` list when
  authentication is enabled. Every entry must be a valid non-empty GUID. After
  cryptographic validation, exactly one v2 `azp` claim must match an approved
  calling application. Missing, malformed, duplicated or unapproved callers and
  the v1 `appid` substitute are rejected. This restricts token acceptance; it is
  not proof of possession or a replacement for delegated scope, user membership,
  PKCE, confidential-client authentication or future session controls. Configure
  only separately approved clients, and restart after changing the allow-list.
- New mapped endpoints require authenticated delegated access by default.
  Explicit public exceptions are liveness, System metadata, Development OpenAPI
  and the safe unknown-route 404 handler. No business endpoint is introduced.
- Key membership by `(tid, oid)`, never display name/email or `oid` alone.
  `IMembershipPermissionStore` must decide each request against current
  server-owned account, organisation, laboratory and permission state. Route IDs
  select a resource; headers and token laboratory/role claims do not grant
  membership. Carry verified scope into later application commands and SQL
  predicates; an HTTP policy alone will not enforce database isolation.
- The initial `laboratory.read` policy checks an explicit organisation/laboratory
  route pair plus current membership. The shipped provider denies everything
  until a persistent implementation is added. Test grants exist only in the test
  assembly. Revoked membership and changed laboratory access take effect on the
  next request with the same token; this does not claim immediate Entra directory
  account revocation or continuous-access evaluation.
- Use a same-origin BFF/session boundary for the Next.js browser app. The local
  protocol foundation uses `openid-client` 6.8.8 for authorisation-code flow with
  S256 PKCE, independent state/nonce/browser binding and verified RS256 ID-token
  signatures. Client authentication uses certificate-based PS256 `private_key_jwt`
  with the SHA-256 certificate thumbprint and exact token-endpoint audience.
  Tokens stay server-side; no token enters local/session storage or browser
  JavaScript. Durable storage and private credential wiring are not implemented.
- A later simulator must use a separate workload identity with only laboratory
  intake permissions, not the human delegated scope or validation permissions.
  No workload permission, credential, registration or token issuance exists yet.

## Permission Boundaries

| Capability                              | Current implementation                                         | Future grant boundary                                          |
| --------------------------------------- | -------------------------------------------------------------- | -------------------------------------------------------------- |
| Public bootstrap metadata               | Explicit anonymous access                                      | Non-sensitive only                                             |
| Delegated API access                    | Exact `clis.access` scope                                      | Approved browser/BFF client and admin consent                  |
| Laboratory read                         | `laboratory.read` plus current server membership; default deny | Explicit organisation/laboratory grant                         |
| Patient/order/specimen mutation         | No endpoint or policy                                          | Laboratory-specific operational permissions                    |
| Technical validation                    | No endpoint or policy                                          | Separate technical-review permission                           |
| Medical validation/report release       | No endpoint or policy                                          | Separate medical/release permission                            |
| Membership/configuration administration | No endpoint or policy                                          | Explicit administrative grant; not implicit clinical authority |
| Simulator result intake                 | No endpoint or policy                                          | Separate machine identity and laboratory grant                 |

Entra `roles=Administrator` never implies any row of this matrix. No clinical role
matrix is claimed complete; define each capability with its owning workflow.

## Evidence And Consequences

`AccessControlTests` uses fresh synthetic IDs, ephemeral RSA keys and static OIDC
metadata confined to the test assembly. A rejecting backchannel prevents identity
network calls. Tests exercise 401/403, signature/issuer/audience/lifetime checks,
membership isolation, forged selection, revocation and changed laboratory access.
No private signing key or usable token is persisted.

Authentication is disabled by default (`AzureAd:Enabled=false`). When explicitly
enabled later, tenant/API IDs and allowed caller IDs must be valid non-empty GUIDs,
the allow-list must not be empty, and Audience must equal ClientId.
Live enabling requires separate permission because token validation can
retrieve Entra metadata/signing keys. There is no configured authority, metadata
retrieval or token acceptance in the default mode.

The cost of this conservative boundary is that no user can access laboratory
functionality yet. Real tenant login, approved client/scopes, persistent membership
with disablement/audit, browser sessions, SQL isolation and security review are
required before business APIs or public hosting. Offline token fixtures prove
local validation behaviour, not real Entra compatibility or production readiness.

## Development Directory Setup On 19 October 2026

The user separately authorised Azure CLI sign-in and creation of development
Entra registrations. `CLIS Development API` is single-tenant, requests v2 access
tokens, exposes only the admin-consent delegated `clis.access` scope and uses an
`api://<API client ID>` identifier URI. `CLIS Development Web BFF` is a separate
single-tenant confidential web registration requesting only that scope, with
`http://localhost:3000/auth/callback` reserved as its sole development callback.
The later local protocol increment below supplies that route, but does not enable
connected sign-in or change this reserved directory callback.

Both enterprise applications are disabled and require explicit assignment. The
signed-in operator owns both registrations and enterprise applications. Read-back
checks found no credentials, consent grants, user/app-role assignments, implicit
flows, public-client fallback, SPA/native redirects or pre-authorised clients.
No Microsoft Graph permission was added to either CLIS registration.

Real identifiers are held only in owner-readable generated metadata in the
private Azure CLI profile outside the repository; application defaults remain
disconnected. Client authentication, admin consent, approved user assignments,
live token/session validation and audited persistent membership remain necessary
before enabling sign-in. This permission does not authorise Azure infrastructure
deployment, broad directory/RBAC grants or clinical data processing.

## Local BFF Protocol Increment On 19 October 2026

The server-only engine validates one exact tenant issuer, BFF/API client IDs,
HTTPS origin and derived callback. Discovery, token and signing-key requests are
restricted to Microsoft's HTTPS identity origin, without redirects or browser
credentials. Construction is explicit; default route requests do not discover
metadata or redeem codes. Invalid configuration fails without echoing values.

The browser receives only random 256-bit `__Host-` handles in Secure, HttpOnly,
SameSite=Lax, Path=/ cookies without Domain. Store keys are SHA-256 digests of
those handles, not the handles themselves. Sign-in transactions expire after five
minutes; absolute sessions expire within fifteen minutes or the access-token
lifetime, whichever is shorter. There is no refresh-token scope or refresh flow.
Mutating actions require same-origin form POSTs. Sign-out invalidates the local
CLIS session, not the Entra SSO session.

`AuthStore` is a contract, not a durable adapter. A future implementation must
provide these atomic operations across all application instances:

- `claimTransaction` marks a transaction claimed exactly once while keeping it
  cancellable during code redemption. Replays must not obtain its payload.
- `completeSignIn` checks the claimed, unexpired, uncancelled transaction and
  atomically revokes the previous session and writes the new session. It returns
  false without a session when cancellation, expiry or prior completion wins.
- `cancelSignIn` cancels pending or claimed transactions and revokes any session
  already committed by that transaction. Retain the completion-to-session link
  until that session expires, covering delayed callback responses after logout.

Callback-error cleanup must cancel associated work before clearing the binding
cookie. If cancellation fails, return unavailable and retain the binding for a
later retry. A replacement sign-in also cancels the prior bound transaction
before issuing a new cookie. These rules prevent response cleanup from losing
the handle needed to stop an in-flight callback.

Automatically delete transaction secrets after their five-minute expiry or
completion. Retain only the minimal cancellation linkage until session expiry;
delete session tokens/identifiers on revocation or expiry. Protect token storage
with approved encryption, access controls and retention enforcement before any
real identity is processed. The synthetic Map store exists only in tests.

The `/auth/sign-in`, `/auth/callback`, `/auth/session` and `/auth/sign-out` route
adapter sets no-store/no-referrer responses and sanitises errors and session
status. Runtime routes deliberately do not construct an engine: disabled is the
default, and enabling configuration alone still returns unavailable (503), never
a mock identity. Dashboard and Administration show request-time local readiness,
not live directory, token, membership or laboratory checks.

Remaining gates include a durable adapter with provider concurrency tests,
private client authentication, API token forwarding through the central client,
audited persistent membership and authorised real Entra verification. The source
requires HTTPS; the reserved HTTP localhost redirect is not yet compatible.
Approve local HTTPS and the exact directory redirect separately; do not weaken
cookie security. Before live use, verify callback-query, cookie, header and token
redaction in development, proxy, hosting and diagnostic logs, plus bounded login
rate limits. Do not enable Entra sign-in or start clinical endpoints on the
strength of synthetic issuer tests.

## API-Owned Access Store On 19 October 2026

The user approved the [API-owned access store design](../../superpowers/specs/2026-10-19-api-owned-access-store-design.md).
The .NET API is the sole owner of durable sign-in transaction, session and
membership state. The Next.js BFF keeps OpenID Connect and the opaque cookie, and
reaches that state only through `AccessStoreClient`, which implements the
existing `AuthStore` contract over HTTPS to `/internal/v1/access/*`. Next.js
holds no SQL driver, connection string or database permission.

Implemented and tested locally (plan Tasks 1-6):

- Contracts and ports: SHA-256 hex digests as the only lookup keys, fixed
  lifetimes (transactions five minutes, sessions fifteen minutes) and
  `IAccessSessionStore` with an `AccessStoreUnavailableException` failure model.
- Envelope encryption: AES-256-GCM with a fresh data key per record, bound to a
  purpose string as associated data, behind an `IKeyWrapper` port. The only
  adapter is the Key Vault wrapper described below, which is gated to synthetic
  development; the key provider for real data is a separate approval.
- A separate workload identity scheme for the BFF with its own app role, an
  approved-caller list disjoint from the user caller list (compared as parsed
  GUIDs) and no `scp`. A user token, ID token or workload token never stands in
  for the other.
- Dual-identity completion: the BFF sends the workload token in `Authorization`
  and the delegated user token in the body. The API validates the user token
  independently with the same rules as the user scheme and derives the subject
  from it. Create, claim, cancel, read and delete need the workload identity and
  an exact digest only.
- Endpoints: all `/internal/v1/access/*` routes require the workload policy, are
  rate limited per workload caller and operation class (reads have a higher limit
  than writes) and answer 429 with `Retry-After`, accept HTTPS requests only
  (plain HTTP is rejected with 400), send `Cache-Control: no-store`, validate
  digests before any store call and map store, key or metadata outages to 503
  with no detail. Session lifetime is capped at fifteen minutes. The API never
  returns the raw session handle.
- The shipped store is `UnavailableAccessSessionStore`, which throws on every
  call. No default path can mint a session. `AccessStore:Enabled` defaults to
  false, as do `AzureAd:Enabled` and `Persistence:Enabled`.
- `AccessStoreClient` accepts only the exact success status of each operation,
  never echoes tokens or Problem Details into errors, rejects a base URL with a
  path and is not wired into any runtime route.

Transaction states are `Pending`, `Claimed`, `Completed`, `Cancelled` and expired.
Completion and cancellation serialise on the transaction. If cancellation wins,
completion cannot create a session; if completion commits first, cancellation
revokes the linked session. A repeated claim or completion returns a generic
conflict, never a cookie. The SQL provider below implements these outcomes with
conditional updates, and the SQL suite exercises them against a real database.

The SQL provider (plan Tasks 7 and 9) is implemented in
`SqlAccessSessionStore` with an EF Core migration. Claim, completion and
cancellation are single conditional `UPDATE` statements, and completion and
revocation share one transaction. Session secrets are encrypted with the subject
bound into the associated data, so a row whose tenant or object columns were
altered cannot be decrypted. The migration creates two database roles:
`clis_access_app` (select, insert and update; it revokes by update and never
deletes) and `clis_access_cleanup` (select and delete only). The Worker removes
expired rows through the cleanup role's operation and is built without a key
wrapper, secret protector or session store, so it cannot unwrap session secrets.
Cleanup keeps a completed transaction one minute past its session's expiry,
because that transaction is the only link for revoking the session. **In the
deployed dev database on 21 October 2026** the API identity is a member of
`clis_access_app` and the Worker identity of `clis_access_cleanup`, each created
as a contained user from its client ID; no other grants exist.

The SQL suite ran against a dedicated synthetic-only Azure SQL Database test
server (Entra-only, `germanywestcentral`). Azure SQL Database is the only
database target of this product, so there is no classic SQL Server to verify;
the suite therefore tests the platform that is deployed.

**Task 8 implemented on 20 October 2026, after the retention decision below:**
`access.MembershipGrant` holds current state (a filtered unique index allows one
active grant per subject, laboratory and permission) and `access.MembershipGrantEvent`
is append-only. `MembershipGrantService` writes a grant change and its event in
one transaction. `SqlMembershipPermissionStore` allows a request only for an exact,
active, unexpired grant, and a store outage denies it. The application role can
select, insert and update grants but only select and insert events; the cleanup
role can select and delete. The cleanup erases an ended grant with all its events
after the configured period (default 24 months, 12 to 36 enforced). The SQL
membership store is registered only in the API when persistence and the access
store are both enabled; the runnable default still denies all access. The
schedule is provisional (see below) and still needs data protection officer or
legal confirmation before any real identity is granted. A Key Vault key wrapper
exists (next section) but is not deployed or enabled, so an enabled access store
still fails startup in every deployed environment by design, and
no operator front-end for grants exists.

Not covered by any approval yet: private workload credentials, the API app role,
consent and assignment in Entra, the key-management provider, local HTTPS and the
exact Entra redirect change, runtime wiring of the BFF engine, an operator
front-end for grants and live sign-in.

## Key Vault Key Wrapper On 21 October 2026

`KeyVaultKeyWrapper` wraps the 256-bit data keys with `RSA-OAEP-256` through a
managed identity only (system-assigned, or user-assigned by client ID) and never
falls back to a developer or interactive credential. The key URI must be a
versioned Azure public-cloud Key Vault key URI of at most 128 characters; a stored
version may select another version of the same configured vault and key, never
another endpoint. Provider results are checked for algorithm, key ID and length,
plaintext buffers are zeroed on failure, and every provider failure becomes the
generic `AccessStoreUnavailableException`. It is registered by the API only, never
by the Worker.

Registration is off by default and fails startup unless the environment is
`Development` or `Dev`, `SyntheticDevelopmentApproved` is explicitly true, a
declared EU region and a valid key URI are given, and no other wrapper is
registered. `Production` and `Staging` are refused. The region is a declaration,
not proof of residency, and the synthetic flag is a technical gate, not approval
to retain real identities.

**Private connectivity, 21 October 2026.** The owner approved private
connectivity. A virtual network in the apps region (`francecentral`) now holds the
Container Apps environment (internal only) and private endpoints for the Key
Vault and the main SQL server, both of which keep public network access disabled
and reach their private DNS zones from that network. Private endpoints may point
at resources in another region; the data stays in the EU. The recurring cost is
about two private endpoints plus DNS, within the development budget. Egress is the
platform default with no NAT gateway or firewall, so outbound access is **not**
restricted; that needs a separate design before real data.

**Wrapping key.** Creating a key is refused while public access is off, even
through the Azure resource API (`ForbiddenByConnection`). The key was therefore
created once in a short, scripted maintenance window (temporary operator role and
firewall rule, then both removed and public access set to `Disabled` again,
checked afterwards). The API identity holds only the wrap/unwrap crypto role on
the vault, the Worker none. This was proven from inside the network with a
one-off job that used the real identities: the vault and SQL names resolve to
private addresses, the API identity wraps and unwraps a random 256-bit key
through `RSA-OAEP-256`, and the Worker identity is refused. The main database was
migrated in the same kind of window with an idempotent script. Both identities
then signed in to it from the network with exactly the rights of their role.
Not done: enabling the wrapper or the access store in the apps, which still
requires live Entra authentication, real app registrations and explicit workload
client IDs. The apps therefore stay in bootstrap mode.

## Membership Event Retention Decision On 20 October 2026

The user delegated this decision in chat on 20 October 2026 ("set the retention
period yourself, the main thing is that it is lawful"). This section is the
engineering owner's proposal under that delegation. It is **not legal advice and
not a compliance determination**. It is provisional and valid for synthetic data
only. Before any real identity is processed, the controller's data protection
officer or legal counsel must confirm it, and the records of processing and any
required data protection impact assessment must cover it (repository safeguard 17).

**Owner approval, 21 October 2026.** The product owner approved the 24-month
schedule in chat. That is the owner's decision and I record it as such. It is not
legal advice and not a data protection officer's sign-off, so the condition above
still stands before any real identity is processed.

**Purpose.** Access control for laboratory resources and accountability for it:
being able to show who held which permission in which laboratory, when, who
granted or revoked it and on which approval, so that suspected unauthorised
access can be investigated. No other use is intended, in particular no
performance monitoring of staff and no analytics.

**Intended legal basis, to be confirmed by the controller.** Security of
processing and accountability (GDPR Articles 5(1)(f), 5(2) and 32), with Article
6(1)(f) as the likely lawful basis for the processing itself. This is an
assumption for the data protection officer to check, not a conclusion.

**Data.** Pseudonymous identifiers only: the directory tenant and object IDs of
the subject and of the acting operator, organisation and laboratory IDs, the
permission, timestamps, a correlation ID and a reason of at most 256 characters.
The reason must be an approval reference. It must never hold names, e-mail
addresses, patient data or other health data. These identifiers still count as
personal data.

**Schedule.**

| Record                               | Retained                                                           |
| ------------------------------------ | ------------------------------------------------------------------ |
| Active grant and its events          | While the grant is active                                          |
| Revoked or expired grant, its events | 24 months after the grant ended (revocation or expiry), then erase |
| Session and sign-in transaction rows | Already bounded: minutes, removed by cleanup                       |

All records of one grant leave together, so history never outlives its grant by
less than the period and no event is deleted while its grant is still active. The
period is configurable, default 24 months, and startup rejects values below 12 or
above 36 months, so retention can neither disappear nor become open-ended.
Deletion runs only through the cleanup role, in bounded batches. The application
role can insert and select events but cannot update or delete them.

**Why 24 months.** It follows the data minimisation and storage limitation
principles and sits at the upper end of the 12 to 24 month range commonly used
for authentication and audit records. It is long enough to cover incident
investigation and annual audit cycles, and no longer than needed. I did not
identify a statutory minimum for this specific record type. Retention periods
for clinical documentation are a separate matter and do not apply to access
grant events. A legal hold, regulator request or contract may require a longer
period; change it then by configuration and amend this section.

**Limits of this decision.** It does not address data subject requests, which
the controller must handle with the accountability exception in mind, nor
cross-border transfers (the dev environment is in Germany West Central), nor
processor agreements, nor backup retention in the database service. No real
identity may be granted a membership until those are reviewed.

References: [Microsoft JWT bearer guidance](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/configure-jwt-bearer-authentication?view=aspnetcore-10.0),
[openid-client](https://github.com/panva/openid-client),
[Entra access tokens](https://learn.microsoft.com/en-us/entra/identity-platform/access-tokens),
[Entra token claims](https://learn.microsoft.com/en-us/entra/identity-platform/access-token-claims-reference),
[First Result plan](../../superpowers/plans/2026-10-18-first-result.md).
