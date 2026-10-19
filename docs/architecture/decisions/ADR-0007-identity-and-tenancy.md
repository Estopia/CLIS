# ADR-0007: Identity And Laboratory Access

**Status:** Accepted for the local access-control foundation. Connected identity, browser sessions and persistent membership remain gated.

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
- Choose a future same-origin BFF/session boundary for the Next.js browser app:
  supported OIDC authorisation-code flow with PKCE, server-side token storage,
  Secure/HttpOnly session cookies, deliberate SameSite/CSRF/session-expiry and
  sign-out handling. No token in local/session storage or browser JavaScript.
  Session management, token acquisition and UI sign-in are not implemented here.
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
That route and the BFF/session implementation do not exist yet.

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

References: [Microsoft JWT bearer guidance](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/configure-jwt-bearer-authentication?view=aspnetcore-10.0),
[Entra access tokens](https://learn.microsoft.com/en-us/entra/identity-platform/access-tokens),
[Entra token claims](https://learn.microsoft.com/en-us/entra/identity-platform/access-token-claims-reference),
[First Result plan](../../superpowers/plans/2026-10-18-first-result.md).
