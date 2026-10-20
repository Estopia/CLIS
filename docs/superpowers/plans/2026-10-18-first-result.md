# CLIS Milestone 1: First Result Implementation Plan

> **For agentic workers:** Use the `executing-plans` or `subagent-driven-development` workflow when this plan is explicitly authorised for implementation. Track the checkboxes and run focused tests after each change. This document is a plan, not permission to create cloud resources, register identities, deploy or start clinical use.

**Goal:** Demonstrate one attributable, synthetic chemistry workflow from Entra sign-in to a validated result, versioned report and corresponding FHIR R4 resources.

**Architecture:** Extend the existing .NET modular monolith with small application modules, backed by SQL Server and explicit organisation/laboratory boundaries. Keep the Next.js/Carbon shell and central API client. Use durable asynchronous result processing and an outbox for interoperability, with SQL authoritative for workflow state.

**Tech Stack:** Node.js 24, pinned pnpm, Next.js App Router, React, TypeScript, Carbon, .NET 10, ASP.NET Core, EF Core SQL Server, xUnit, Playwright, Bicep; maintained barcode, PDF and FHIR libraries selected with licence/security review when their task starts.

**Spec:** [Original PRD](../../../CLIS-Product-and-Requirements.md), especially sections 3, 10, 17, 18, 27, 28, 34, 36, 37, 48 and 49. The PRD remains unchanged. This milestone intentionally spans narrow parts of several roadmap releases; it is not a claim that v0.1 through v0.6 are complete.

## Global Constraints

- Synthetic data only. Early Development. Not for clinical use.
- No new Azure login, subscription query, Entra registration, resource creation, image push, deployment or live service connection without a separate explicit authorisation.
- No clinical feature is implemented by writing this plan. Keep the current bootstrap runnable without credentials or a database.
- Real authentication is a prerequisite for exposing business endpoints. A test authentication handler may exist only in the test assembly, never as a runnable application login bypass.
- Preserve Domain isolation, independent Contracts and the existing module/project dependency direction.
- British English and Carbon remain the UI conventions. Plan German localisation boundaries; do not claim German UI is already implemented.
- Clinical changes require attributable audit records and preserved history. Do not silently overwrite measurements, reference ranges, validation decisions or released reports.
- Do not log patient data by default. Do not put health data, tokens or connection strings into ordinary diagnostic logs.
- No new branch, worktree, commit, licence or publishing operation is implied by this plan.

## Starting Point

At bootstrap completion the repository had 15 navigation routes, static placeholders, a typed HTTP client, two public bootstrap API endpoints, an idle Worker and an idle analyser simulator. Persistence, telemetry and messaging remain disabled by default. Clinical models, SQL schema, report generation and FHIR synchronisation do not exist. Bicep is locally compiled architecture code, not a deployed or connected environment.

**Authorised local continuation, 18 October 2026:** the API access-control foundation now validates signed tokens offline, defaults new mapped endpoints to authenticated delegated access and checks laboratory permissions through server-owned membership. Authentication remains disabled and the runnable membership provider denies all access. There is no live sign-in, browser session or business endpoint. Task 1 is **partially implemented; its live-login and persistent-membership gates remain open**. Do not start Task 2 or clinical APIs on the strength of offline fixtures.

Retain `/health` as liveness. Add a separate readiness contract only when real dependencies and failure semantics exist. Do not silently turn a liveness probe into a database check.

## Delivery Order

| Task                                    | Depends On     | Independently Reviewable Outcome                               |
| --------------------------------------- | -------------- | -------------------------------------------------------------- |
| 1. Access and tenancy                   | Scope approval | Protected API and verified organisation/laboratory context     |
| 2. Persistence and audit                | 1              | Tenant-scoped SQL transactions and durable audit evidence      |
| 3. Patient and chemistry order          | 2              | Synthetic patient with one requested examination               |
| 4. Specimen and barcode                 | 3              | Received serum specimen and readable identifier                |
| 5. Simulator and asynchronous ingestion | 4              | Query, work order and idempotent durable result intake         |
| 6. Result interpretation                | 5              | Versioned numeric result, range snapshot and explainable flags |
| 7. Review, validation and report        | 6              | Explicit human validation and immutable report version         |
| 8. FHIR representation and delivery     | 7              | Correct resources and reliable, reconcilable publication       |
| 9. End-to-end evidence                  | 1–8            | All 18 PRD milestone steps demonstrated and traceable          |

Keep these tasks sequential until access, tenant identity and persistence contracts stabilise. UI and application implementations can then proceed in parallel only where they consume an agreed API contract. Do not build every module's CRUD screens first.

## Task 1: Access And Tenancy

**PRD:** CLIS-REQ-001–010 and 011–018.

**Files:** Extend `backend/src/Clis.Api/Configuration/AzureAdOptions.cs`, `Program.cs`, `apps/web/src/lib/api/client.ts` and the application shell. Add narrowly scoped API authentication/authorisation files, organisation-context types in Application, a test-only authenticated factory under `backend/tests/Clis.Integration.Tests`, and `docs/architecture/decisions/ADR-0007-identity-and-tenancy.md`.

**Contract:** Derive the authorised organisation/laboratory from verified identity plus server-side membership. Neither a route ID nor a browser-supplied organisation header grants access. Recommend one explicit organisation/laboratory for the demonstration while testing isolation with a second synthetic organisation; do not design isolation out of the schema.

- [x] Record the initial Entra tenant model, user-to-organisation mapping, capability boundaries, browser BFF/session choice, delegated API scope and separate future simulator identity in [ADR-0007](../../architecture/decisions/ADR-0007-identity-and-tenancy.md). Connected registration/session implementation and clinical role permissions remain gated; no tokens in local storage.
- [x] Add failing integration coverage using test-only protected probes: anonymous request → 401; signed-in subject lacking permission → 403; wrong organisation/laboratory membership → denial; missing/invalid issuer or audience → rejection. Bootstrap health/info remain explicitly public. All 47 access cases pass with real JWT validation and no external calls, including default-policy scope, diagnostic privacy and explicitly approved calling-application checks. Live tenant sign-in and persistent membership remain gated.
- [x] Add the API-owned access store contracts, encryption, workload identity, internal endpoints and BFF client locally (see [ADR-0007](../../architecture/decisions/ADR-0007-identity-and-tenancy.md)). The durable SQL store, SQL membership with append-only grant events and cleanup are implemented and tested against a synthetic-only Azure SQL Database test server; the retention schedule is provisional pending data protection officer or legal confirmation. The runnable provider still denies all access and no live gate was met.
- [x] Add the disconnected server-only BFF protocol and route foundation with a maintained OIDC library, signed synthetic issuer tests, state/nonce/PKCE, secure opaque cookies, expiry/rotation and atomic sign-in cancellation. Dashboard/Administration show honest readiness without clinical placeholder counters. This does not supply a durable store, runtime private credential, API forwarding, membership or real sign-in; see [ADR-0007](../../architecture/decisions/ADR-0007-identity-and-tenancy.md).
- [ ] Implement authentication and policies using supported Microsoft/OIDC libraries. Keep identities in test fixtures confined to the test project. Test account disablement and active-laboratory changes without trusting stale client selection.
- [ ] Add Carbon sign-in/sign-out and active organisation/laboratory state, with loading, expired-session and forbidden states. No mock signed-in view.
- [ ] Obtain separate explicit permission before any Entra directory action or live sign-in check. Until real login succeeds against an authorised test tenant, mark this task's live-login acceptance blocked, not complete.

**Gate:** Policy/isolation tests pass locally; issuer/audience and live login are demonstrated only after the identity permission gate. Do not expose subsequent business APIs publicly before this gate is met.

## Task 2: Persistence And Audit Foundation

**PRD:** Sections 18, 27, 29, 34, 36 and 37; organisation isolation requirements above.

**Files:** Extend `backend/src/Clis.Infrastructure/Persistence/ClisDbContext.cs` and dependency registration. Add module-specific EF configurations/migrations under Infrastructure, audit contracts/use cases under Application, and SQL-backed integration fixtures under `backend/tests/Clis.Integration.Tests`. Add `docs/architecture/decisions/ADR-0008-transactional-integrity.md`, a risk register and a requirements-to-tests matrix under `docs/product/`.

**Contract:** Business identifiers and queries are scoped to an authorised organisation/laboratory. Use database uniqueness, foreign keys, optimistic concurrency and transactions, not frontend validation alone. An audit event records event ID, UTC timestamp, actor/service identity, organisation/laboratory, action, entity/version, reason where required and correlation ID. Audit storage is a protected data store, not ordinary application logging.

- [ ] Add failing SQL-provider tests for cross-organisation associations, uniqueness, concurrent updates and an audit-write failure rolling back its business mutation.
- [ ] Introduce only the schema required by the current slice. Add tenant-aware foreign keys and concurrency tokens; keep audit writes in the same transaction as local state changes. Restrict audit modification through application permissions and database grants.
- [ ] Add a controlled migration command/process with explicit configuration. Do not run `Migrate` or `EnsureCreated` automatically during host startup, and never include a real connection string in source.
- [ ] Create a deterministic synthetic fixture command that refuses non-development/test environments. Start with a few records, not the PRD's eventual 100,000-result demo dataset.
- [ ] Run SQL integration tests on supported SQL Server infrastructure, such as an ephemeral x64 Linux CI container. macOS arm64 is not proof of native SQL Server support; do not substitute retired Azure SQL Edge, LocalDB or EF in-memory and claim provider coverage. Any remote/Azure database requires separate permission.

**Gate:** Migrations apply to an empty synthetic test database; transaction, rollback, tenant-isolation and concurrency tests pass. Database-involving development must be explicit; default bootstrap mode remains disconnected.

## Task 3: Synthetic Patient And Chemistry Order

**PRD:** CLIS-REQ-019–023, 029–032 and 036–038, with duplicate-awareness from 024. Patient merge, complete history, profiles and the full catalogue administration remain separate work.

**Files:** Add `Modules/Patients` and `Modules/Orders` in Domain/Application, matching Contracts and API endpoint files, module EF configurations, and focused patient/order tests in the existing test projects. Replace only the corresponding placeholder pages under `apps/web/src/app/patients/` and `orders/`; keep reusable feature components near their module.

**Contract:** Use versioned `/api/v1/patients` and `/api/v1/orders` endpoints, bounded/paginated searches, stable identifiers and the existing Problem Details format. Order creation validates patient ownership, requesting organisation and catalogue/test eligibility server-side.

- [ ] Add failing tests for patient creation/search, duplicate external identifiers within an organisation, cross-organisation reads and order creation for an unavailable test or foreign patient.
- [ ] Implement one synthetic patient and one configurable chemistry examination, with explicit serum requirement, unit and method metadata. Do not invent medically validated configuration or imply sample values are clinical recommendations.
- [ ] Add patient selection, order creation and clear empty/loading/error states using Carbon forms and tables. Keep labels visible; focus the first invalid field and associate errors programmatically.
- [ ] Verify that repeating an order-creation request under its idempotency contract cannot create a second order. Document 400/401/403/404/409 responses in OpenAPI without exposing another organisation's existence.

**Gate:** An authorised user can create/search a synthetic patient and create one chemistry order; the audit trail contains both mutations. Browser and API negative cases pass.

## Task 4: Serum Specimen, Barcode And Receipt

**PRD:** CLIS-REQ-041–048; worklists are limited to the received specimen needed by this slice.

**Files:** Add Specimens module types/use cases/contracts/endpoints and EF configuration; extend order creation transactionally as needed. Replace specimen/worklist placeholders only where the workflow now exists. Add barcode rendering/printing through a maintained library, not a handwritten encoder.

**Contract:** Generate an opaque, unique specimen identifier scoped and looked up safely. The barcode encodes the specimen identifier, not patient demographics. Model explicit transitions such as `Created → Collected → Received`; record collection/receipt separately and retain event history.

- [ ] Add failing tests for duplicate identifiers, invalid transitions, repeated receipt, cross-laboratory lookup and receipt timestamps earlier than collection where the agreed policy forbids them.
- [ ] Generate the required serum specimen from the ordered test's configuration. Do not create all possible specimen types or implement aliquots/storage/disposal in this task.
- [ ] Render a stable, printable barcode label with a human-readable identifier and synthetic-only marking. Verify encoding/decoding with the chosen library and inspect an actual printed/scanned label before claiming physical scanner support.
- [ ] Add authorised receipt and a minimal worklist. Audit creation, label generation/reprint where relevant and receipt; distinguish idempotent repeats from conflicting state changes.

**Gate:** A received specimen can be found reliably by its barcode; no order/test/patient identity changes can be smuggled through a barcode query.

## Task 5: Simulator Query And Durable Asynchronous Intake

**PRD:** CLIS-REQ-076, sections 16, 17 and milestone steps 7–10. Native ASTM/HL7 v2 and real instrument networking remain excluded.

**Files:** Extend `backend/tools/Clis.AnalyzerSimulator`, API analyser endpoints, Application/Infrastructure analyser integration code and `Clis.Worker`. Add contract tests alongside existing integration tests and simulator usage documentation.

**Contract:** A simulator queries a barcode under an authorised laboratory/device identity and receives only outstanding, mapped tests. Result submissions contain an immutable message ID, specimen ID, test/method code, numeric value, unit and UTC measurement time. Intake returns 202 only after durable acceptance, never after adding to an in-memory list.

- [ ] Add failing tests for unknown/not-received specimens, wrong device/laboratory, unmapped tests, malformed values/units, duplicate messages and the same message ID reused with a different payload.
- [ ] Agree the work-order/result DTOs before parallel simulator/API edits. Add deterministic simulator scenarios for a normal result, a flagged result, duplicate delivery and an invalid-unit message; label all output synthetic.
- [ ] Persist an inbox and processing status. Implement cancellation-aware Worker processing, bounded retries and an inspectable terminal failure state. Crash/restart must not lose accepted submissions or produce a duplicate clinical result.
- [ ] For cloud-free development, use an explicitly enabled durable SQL inbox processor. Keep any Service Bus adapter behind a small transport boundary; do not claim Service Bus delivery was tested locally. Basic Service Bus lacks broker duplicate detection, so application idempotency remains necessary.
- [ ] Test machine identity/permissions separately from human validation permissions. No committed token, anonymous instrument endpoint or universal development credential.

**Gate:** Stop/restart the Worker after acceptance and prove processing resumes exactly once at the business level. Simultaneous duplicate submissions are safe and a conflicting duplicate is rejected/quarantined visibly.

## Task 6: Numeric Result, Range Snapshot And Rules

**PRD:** CLIS-REQ-077, 081–083, 087–090, 091–098 and 099–110 for a deliberately limited rules subset.

**Files:** Add Results and ReferenceRanges Domain/Application modules, persistence mappings, contracts and focused domain tests. Replace the results placeholder with one result workspace; no generic rules editor.

**Contract:** Store numeric values without binary-floating-point rounding surprises, preserve the received unit/source/time, retain the applicable reference-range and rule versions, and expose reasons alongside flags. Distinguish measurement, ingestion and processing timestamps. Do not silently convert unknown units or treat a missing range as normal.

- [ ] Start with table-driven failing tests for lower/upper boundary inclusion, outside-range values, missing/ambiguous configuration, method/specimen mismatch, unit mismatch, precision and historical range retention after a configuration change.
- [ ] Select a configured, versioned range deterministically and snapshot it on the result. Use approved synthetic-only fixtures; do not hard-code clinically authoritative reference values into the domain.
- [ ] Implement a small explainable rule pipeline: required-field/unit/mapping checks, range flags and explicit manual-review blockers. Version rule evaluations and record their inputs/reasons. Include defined age/sex-dependent behaviour only when its semantics and data requirements are agreed and tested.
- [ ] Add the PRD's rule-execution step without automatic report release: a successful rule evaluation means eligible for human review, not automatically validated. Critical limits, delta checks, QC and autonomous validation are separate, risk-reviewed increments.
- [ ] Show source, timestamps, units, range, flags, processing errors and audit context in the Carbon workspace; status must not rely on colour alone.

**Gate:** Changing catalogue/range configuration cannot rewrite a historical interpretation. Invalid/unsupported input remains visibly unvalidated and cannot reach reporting as a valid result.

## Task 7: Human Validation And Versioned Report

**PRD:** CLIS-REQ-099–103 and sections 23, 27, 37; report requirements from the PRD's reporting section. Medical review and technical review remain distinct permissions/states.

**Files:** Add focused Validation and Reports use cases/contracts, report persistence/storage boundary and a reviewed report template. Extend the results/validation/reports routes and existing test projects.

**Contract:** Validation operates on a specific result version using optimistic concurrency. Report release snapshots the validated content and creates an immutable numbered version. Corrections create new linked versions with reasons; earlier results/reports and actor/time evidence remain accessible.

- [ ] Add failing tests for insufficient permission, blocked rules, stale result version, validating a subsequently changed result, releasing an unvalidated result and correcting a previously released report.
- [ ] Implement explicit technical validation and the agreed medical-release policy; require the proper permission and a reason for supported overrides. Do not allow a generic status update endpoint to bypass the workflow.
- [ ] Create one deterministic laboratory report template and a PDF using a maintained library after licence/security review. Check identifiers, specimen, values, units, ranges, flags, authorship, timestamps and version; mark it synthetic/not for clinical use.
- [ ] Authorise every report download, keep blobs/private files inaccessible anonymously, and record report generation/release. Do not log generated contents or turn storage object URLs into unrestricted public links.

**Gate:** A concurrent edit invalidates stale validation/release attempts. The signed-in authorised reviewer can release the correct synthetic report, and audit/history proves exactly what was released.

## Task 8: FHIR R4 Representation And Reliable Publication

**PRD:** Section 18 and milestone step 17.

**Files:** Add a focused FHIR adapter in Infrastructure, application publication/outbox processing, Worker registration and contract fixtures under the existing integration tests. Keep FHIR SDK types out of Domain and the authoritative SQL model.

**Contract:** Map stable identifiers and references for Patient, ServiceRequest, Specimen, Observation and DiagnosticReport. Preserve laboratory organisation, units, statuses, effective/issued timestamps and report/result versions. Use a maintained FHIR R4 SDK and explicit profile/terminology choices; do not fabricate LOINC or assume terminology licences.

- [ ] Add failing contract tests for broken references, incorrect statuses/units, duplicate publication, corrected report versions and a target outage followed by retry. Validate emitted resources against agreed R4 profiles, not just JSON parsing.
- [ ] Persist publication intent in the same transaction as the triggering local workflow change. Publish from the outbox with stable identities, idempotent updates, bounded retry and an operator-visible failed/reconciliation state.
- [ ] Keep a released local report available during an interoperability outage while visibly marking publication pending/failed. Never report FHIR publication complete before confirmed acceptance.
- [ ] Test serialization, validation and adapter failure behaviour locally with a controlled test server. Separately authorise AHDS access, its data-plane role, identity, network path and cost before any live call. Enable neither the existing FHIR template nor telemetry as a side effect of this task.

**Gate:** All five resource types validate, link correctly and retry without duplication. Local contract evidence is labelled separately from live AHDS evidence; production interoperability is not inferred from fixtures.

## Task 9: Traceable End-To-End Evidence

**Files:** Extend the existing Playwright suite only with the now-working workflow; add SQL/API integration scenarios to existing projects. Update the risk register, traceability matrix, security model, API documentation and runbook under `docs/`.

- [ ] Run the original bootstrap gates and the new domain/SQL/authentication/contract tests. Keep fast cloud-free checks separate from explicitly authorised external-service tests.
- [ ] Demonstrate all 18 PRD section 49 steps with a small deterministic synthetic dataset and an audit timeline. Add an abnormal-result/manual-review path, duplicate submission, worker restart, stale validation attempt and FHIR outage/recovery.
- [ ] Test organisation isolation across reads, mutations, barcode lookup, asynchronous intake, reports and FHIR publication. Capture the actor/organisation boundary at enqueue time; do not trust mutable message fields later.
- [ ] Check desktop/mobile keyboard operation, labels/errors, contrast, forced colours and report output. Do not treat automated accessibility tests as screen-reader or clinical-usability sign-off.
- [ ] Link each claimed requirement to implementation and named test evidence. Record open hazards, residual risks and the intended-purpose review; do not infer certification, safety or commercial readiness from a passing demo.

**Local verification commands:** Retain `pnpm check`, `pnpm web:smoke` and the locked Release .NET sequence in [getting started](../../development/getting-started.md). Add documented SQL and live-integration commands only with the corresponding fixtures/configuration and permission gates; do not add deployment to `check` or `setup`.

## Milestone Acceptance Matrix

| PRD Step                    | Evidence Required                                                                | Task |
| --------------------------- | -------------------------------------------------------------------------------- | ---- |
| 1. Entra sign-in            | Real authorised test-tenant sign-in, verified API access and denied access cases | 1    |
| 2. Create synthetic patient | Patient record and attributed audit event                                        | 3    |
| 3. Chemistry order          | Catalogue-backed examination and ownership checks                                | 3    |
| 4. Serum specimen           | Correct specimen requirement and unique identity                                 | 4    |
| 5. Barcode                  | Encoded/decoded specimen identity and printable label                            | 4    |
| 6. Receipt                  | Legal transition, responsible actor and timestamp                                | 4    |
| 7. Barcode query            | Authorised simulator lookup                                                      | 5    |
| 8. Requested tests          | Only applicable outstanding mapped work                                          | 5    |
| 9. Generate results         | Deterministic synthetic simulator scenario                                       | 5    |
| 10. Asynchronous arrival    | Durable acceptance, Worker restart and idempotency evidence                      | 5    |
| 11. Reference range         | Deterministic selection and immutable version snapshot                           | 6    |
| 12. Flags                   | Boundary/invalid-input tests and visible explanations                            | 6    |
| 13. Validation rules        | Versioned evaluation and explicit blockers, without silent release               | 6    |
| 14. Human review            | Complete result context and permission checks                                    | 7    |
| 15. Human validation        | Actor/time/version-bound transition and concurrency evidence                     | 7    |
| 16. Laboratory report       | Correct immutable report version and authorised retrieval                        | 7    |
| 17. FHIR resources          | Five linked R4 representations and confirmed authorised publication              | 8    |
| 18. Audit trail             | Every relevant mutation, correction and release attributable                     | 2–9  |

Do not mark **First Result complete** if Entra sign-in or confirmed FHIR publication is still represented only by a test double. A cloud-free demonstration is a useful intermediate checkpoint, explicitly labelled as such.

## Separate Azure Readiness Gate

Only after a new explicit request: approve the environment/budget and data residency, identity/app registrations, web hosting, TLS/proxy/CORS model, private network/DNS paths, SQL contained users/grants, scoped data roles, migration process, image build/push sequencing, backups, monitoring/privacy and rollback. Review the intentionally inaccessible services in the current Bicep definitions rather than simply opening their public endpoints.

Do not deploy the compilation fixtures. Enabling FHIR, external ingress or real telemetry requires its own reviewed configuration and authorisation. Keep all deployed demonstration data synthetic; real laboratory pilots need a separate legal, privacy, security, intended-purpose and operational assessment.

## Explicitly Outside This Milestone

Full patient merge/history, large demo seeding, order profiles, aliquots, complete inventory/lot tracking, delta checks, critical notification/read-back, QC/Westgard, autovalidation release, real analyser protocols, HL7 v2, microbiology, blood bank, advanced analytics, AI, production deployment and commercial readiness. The PRD's potassium emergency scenario is a later milestone, not a substitute for a narrowly verified first result.

## Recommended Next Action

Start with Task 1's identity/tenancy decision and failing authorisation/isolation tests, then agree a supported SQL test environment for Task 2. Request live Entra/Azure permissions separately. Keep the remaining shell routes honest placeholders until their corresponding task has working behaviour and evidence.
