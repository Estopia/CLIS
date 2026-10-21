# CLIS Infrastructure Definitions

These are locally validated architecture definitions, not a deployment-ready
environment. No Azure resources were created or modified. No Azure CLI, account,
subscription, credentials, directory access or Azure connection is required for
compilation. Do not deploy these definitions during bootstrap. Existing resource
groups are assumed by the template scope; none is created here.

## Module Map

| Module                       | Definitions and deliberate boundaries                                                                                                                                                            |
| ---------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `identities`                 | Separate API and Worker user-assigned identities, each returning resource ID, client ID and principal ID. No Entra directory objects.                                                            |
| `monitoring`                 | Log Analytics and workspace-linked Application Insights; local authentication disabled, 30-day baseline retention and configurable ingestion cap. Application telemetry remains disabled.        |
| `container-registry`         | Configurable Basic/Standard/Premium registry, no admin or anonymous pull; exactly two resource-scoped AcrPull assignments. No push role.                                                         |
| `container-apps-environment` | Consumption environment, internal-only inside the delegated `apps` subnet; console/system diagnostics route to the workspace through Azure Monitor, with no shared keys.                         |
| `container-apps`             | HTTPS-only internal API ingress on 8080 with `/health` startup/liveness/readiness probes; separate Worker with no ingress or custom scaler.                                                      |
| `sql`                        | Entra-only logical server administered by an externally supplied group, disabled public access, TLS 1.2, database with configurable SKU and size. No SQL users or grants.                        |
| `storage`                    | StorageV2, HTTPS/TLS 1.2, OAuth, disabled shared keys/anonymous access/public networking; private reports/attachments containers with 30-day delete protection and versioning.                   |
| `service-bus`                | Only analyzer-events, integration-events and notifications queues; Basic/Standard/Premium, TLS 1.2 and local/SAS authentication disabled. No topics, clients or data grants.                     |
| `key-vault`                  | RBAC, 90-day soft deletion, purge protection and disabled public access. One wrap/unwrap-only crypto grant for the API identity, none for the Worker. No keys, secrets or fabricated references. |
| `network`                    | Virtual network with a delegated `apps` subnet and an `endpoints` subnet, private DNS zones for Key Vault and SQL, and exactly two private endpoints. No public IP, NAT gateway or firewall.     |
| `health-data-services`       | Optional network-restricted workspace and FHIR R4 service; Entra context, service audience, retained version history and no CORS origins. No synchronisation or data grants.                     |

Main embeds ten module deployments and 24 resource declarations including optional
FHIR. All examples disable FHIR, leaving 22 non-deployment resource declarations.
These are template counts, not provisioned resource counts. Every resource uses a
stable API understood by the pinned compiler. The API/Worker module depends on
the registry module completing, including both AcrPull assignments, before image
pull is attempted. Azure role propagation can still lag module completion.

## Names And Tags

`projectName` is limited to eight characters and `regionCode` to five. Both are
lower-cased and stripped to ASCII letters/digits, with non-empty fallbacks. Names
start with `clis-`, contain environment/region where length allows, and end in a
deterministic resource-group-context hash for globally unique namespaces. The hash
also includes the normalised project, environment, location and region label.
Reusing parameters within a resource group produces the same names.

Container App names are at most 31 characters. Registry names are alphanumeric;
storage names are lowercase alphanumeric and at most 23 characters. Key Vault
names use environment, three region characters and a six-character hash, at most
23 characters. Healthcare workspace/FHIR names use truncated prefixes and a
nine-character hash, at most 24 characters. SQL and Service Bus retain longer
readable prefixes within their resource-specific limits. Different resource types
have independent name spaces. Global availability remains unverified.

Tags merge caller values with authoritative `project`, `environment` and
`managedBy: bicep` tags. The region label is not a location selector; examples use
`westeurope`/`weu`, except `dev`, which names `germanywestcentral`/`gwc` and places
only the Container Apps environment and apps in `francecentral` through
`appsLocation` because the main region lacked capacity. Regional availability,
data residency and organisational policy
need separate decisions.

## Parameters And Environment Values

The four examples under `environments/` read these required inputs:

| Environment variable             | Future meaning                                      |
| -------------------------------- | --------------------------------------------------- |
| `CLIS_API_IMAGE`                 | An accessible, built API image reference.           |
| `CLIS_WORKER_IMAGE`              | An accessible, built Worker image reference.        |
| `CLIS_SQL_ADMIN_GROUP_NAME`      | Display name of an authorised existing Entra group. |
| `CLIS_SQL_ADMIN_GROUP_OBJECT_ID` | Object ID of that group in the contextual tenant.   |

No real identities or usable dummy images are committed. These values are needed
only before a separately authorised future deployment. Local compilation injects
a fresh random UUID, a clearly labelled synthetic group and `example.invalid`
image references into child processes only. It overrides inherited CLIS values
for this syntax-only operation, never changes the parent shell, and never writes
fixtures into source parameter files. Ignored compiled parameter JSON contains
fixtures and must never be treated as deployment input or published as such.

Other parameters cover environment, location, project/region labels, tags, ACR and
Service Bus SKUs, SQL SKU/size, monitoring retention/cap, optional FHIR and API
external ingress. CPU/memory pairs are type-checked: 0.25/0.5Gi, 0.5/1Gi, 1/2Gi and
2/4Gi. Per-app replica limits are bounded; examples and invariants also check
minimum does not exceed maximum. Custom parameter combinations still require
independent sizing validation.

Development uses SQL Basic, 5 DTUs and its supported 2 GiB maximum, Basic ACR and
Service Bus, API minimum 0/maximum 1 and Worker minimum/maximum 1. Test is similar.
Staging/prod use illustrative Standard SQL/Service Bus/ACR settings, not approved
commercial sizing. Production SQL is not zone-redundant or resilient sizing by
implication. FHIR and public API exposure remain false in all four examples.

## Credentials-Free Local Validation

Prerequisite: Node.js 24. From the repository root:

```sh
node scripts/install-bicep.mjs
node scripts/infra-build.mjs
node scripts/check-infrastructure.mjs
node --test --experimental-test-coverage --test-coverage-include=scripts/check-infrastructure.mjs --test-coverage-lines=80 --test-coverage-functions=80 --test-coverage-branches=80 infrastructure/tests/invariants.test.mjs
node scripts/infra-build.mjs --format-check
```

The installer downloads only the official standalone Bicep 0.48.1 release asset
and verifies SHA256 before making it executable. Existing matching downloads are
also verified. Supported installer platforms and pinned release digests:

| Platform    | Asset           | SHA256                                                             |
| ----------- | --------------- | ------------------------------------------------------------------ |
| macOS arm64 | bicep-osx-arm64 | `62cd5958c62fa1b738e9b69f24799fabddb90ed83fdb7d6d2563dde376ce479d` |
| Linux x64   | bicep-linux-x64 | `b09ec25a9d376c1f8e33ede6ed22b587f915ad68488d5db77a6f9541748c7f6e` |

The Linux digest was obtained from the official GitHub release API for
`Azure/bicep` tag `v0.48.1`. The build script prefers `.tools/bicep`, then an already
installed standalone `bicep` of exactly that version. It never installs or invokes
Azure CLI. All module imports are local; `build` and `build-params` use
`--no-restore`. Main, all eleven modules and all four examples compile independently
into ignored `.artifacts/bicep/`. Compiler warnings fail the wrapper rather than
being suppressed. Telemetry is opted out in child processes and CI.

On macOS arm64 the wrapper sets `DOTNET_ReadyToRun=0` for Bicep child processes
only. The compressed standalone release intermittently crashed natively on the
development host; this avoids the precompiled-code path implicated in
[dotnet/runtime#123324](https://github.com/dotnet/runtime/issues/123324).
Templates and diagnostics are unchanged. No retry or diagnostic suppression is
used. Direct native commands on Apple Silicon need the same environment setting;
the wrapper applies it automatically for builds and `--format-check`.

For intentional native formatting, without changing any compiled resources:

```sh
.tools/bicep format --pattern 'infrastructure/bicep/**/*.bicep' --insert-final-newline
.tools/bicep format --pattern 'infrastructure/bicep/**/*.bicepparam' --insert-final-newline
```

`--format-check` compares native formatter stdout against source without writing.
The CI workflow performs only compiler download/integrity verification, local
formatting checks, compilation and security tests, with read-only repository
permissions and no Azure identity or credential steps. No artifact upload occurs.

## Compiler Limits And Deployment Gates

Compilation checks syntax, types, local module resolution and linter rules; it
does not contact Azure or prove deployment success, permissions, existing group
membership, role propagation, image existence, unique-name availability, regional
capacity, runtime authentication or policy compliance. Structured template tests
also cannot establish those properties. Diagnostics deliberately use the stable
`2016-09-01` API and its singleton `service` name; runtime category availability
and provider acceptance have not been remotely validated. No preview APIs,
schema escapes or warning suppressions are used.

This infrastructure is intentionally **not production deployment-ready**:

- Only Key Vault and SQL have private endpoints and private DNS, through the `network` module. Storage, Service Bus, the registry and optional FHIR have none (ACR Basic and Service Bus Basic cannot). Egress is the platform default with no NAT gateway or firewall. Container Apps internal ingress is an
  environment-scoped boundary, not proof of private-network isolation.
- Real Entra authentication and authorisation are not implemented by these
  templates or application bootstrap. External API ingress stays false until
  those controls, allowed origins, proxy trust and an exposure decision exist.
- Required API/Worker images must already exist and be accessible with the
  correct registry-scoped identities. The new registry is empty; image build,
  transfer/push, a suitable registry permission model and first-deployment
  sequencing are separately authorised future work. No usable image is implied.
- Azure RBAC does **not** create contained SQL users or execute database `GRANT`
  statements. Future managed-identity database access requires contained users,
  least-privilege grants, a schema and network connectivity. There is no current
  database connection, password or migration here.
- Storage/Service Bus/Key Vault/FHIR data-plane roles are intentionally absent:
  there is no implemented consumer. Future blob roles belong on the needed
  container; messaging sender/receiver roles belong on specific queues. Do not
  use Service Bus Data Owner. A future FHIR writer should be assessed for the
  service-scoped FHIR Data Writer role, not automatically granted broad access.
- Basic and Standard Service Bus retain a public service endpoint. Disabling
  SAS/local authentication does not make that endpoint private. No Premium-only
  firewall or private-endpoint feature is imposed on these SKUs. Premium network
  isolation requires a separate design and budget. Basic cannot support future
  topics, sessions, duplicate detection or transactions merely by changing code.
- ACR Basic/Standard likewise do not imply a private endpoint. Monitoring uses
  Azure Monitor routing rather than shared keys; application export remains off.
  Ingestion caps are not a guaranteed spend ceiling or a substitute for privacy
  controls. Do not log patient data by default.
- Optional FHIR has no consumers, identity grants or synchronisation. Its audience
  uses the public Azure healthcare DNS suffix; sovereign-cloud suitability is
  not established. Version retention is not an immutable clinical audit trail.
- Front Door, web hosting, disaster recovery, auditing, retention/deletion policy,
  key management and commercial/regulatory approval remain separate work.

## Cost Considerations

There are no quoted prices or claims of free idle environments. Validate current
regional pricing and budgets before any separately authorised deployment.

| Resource                | Cost considerations                                                                                                                                                                         |
| ----------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Managed identities/RBAC | Identity declarations are separate from the chargeable services and operations they authorise; do not infer an environment-wide free tier.                                                  |
| SQL                     | Basic and Standard DTU databases are provisioned and bill while idle; backups and redundancy choices can add storage costs. Basic is limited to 2 GiB.                                      |
| Container Apps          | API can scale to zero, but requests, active/idle compute and minimum replicas affect charges. The Worker intentionally keeps one replica with no wake-up scaler and incurs ongoing compute. |
| Consumption environment | No dedicated workload profile is requested; environment/network features and associated service usage still require pricing checks.                                                         |
| ACR                     | Registry tier has ongoing cost independently of image use, plus storage/transfer considerations.                                                                                            |
| Service Bus             | Basic/Standard operations and base charges differ; Premium reserves capacity even when idle. These definitions do not create clinical message traffic.                                      |
| Storage                 | Capacity, operations, versions, retained deleted blobs/containers, backup and egress can all accrue charges. Versioning needs a future lifecycle policy.                                    |
| Key Vault               | Operations and future keys/secrets affect cost. Purge protection prevents immediate permanent deletion; recreation/recovery needs planning.                                                 |
| Monitoring              | Ingestion, retention, queries and export can add cost. Thirty-day retention and a daily cap reduce risk but do not guarantee a fixed maximum bill or complete logging.                      |
| Health Data Services    | Workspace/FHIR capacity, storage and operations may cost even without useful synchronisation. All examples leave FHIR disabled.                                                             |
| Future Front Door       | Not created here; routing tier, WAF, requests, data transfer and private connectivity need a separate estimate.                                                                             |

## Official References

- [Bicep CLI](https://learn.microsoft.com/en-us/azure/azure-resource-manager/bicep/bicep-cli)
- [Pinned official release](https://github.com/Azure/bicep/releases/tag/v0.48.1)
- [Container Apps 2026-07-01](https://learn.microsoft.com/en-us/azure/templates/microsoft.app/2026-07-01/containerapps)
- [SQL 2025-01-01](https://learn.microsoft.com/en-us/azure/templates/microsoft.sql/2025-01-01/servers)
- [Service Bus 2026-01-01](https://learn.microsoft.com/en-us/azure/templates/microsoft.servicebus/2026-01-01/namespaces)
- [FHIR 2024-03-31](https://learn.microsoft.com/en-us/azure/templates/microsoft.healthcareapis/2024-03-31/workspaces/fhirservices)
- [Stable diagnostics 2016-09-01](https://learn.microsoft.com/en-us/azure/templates/microsoft.insights/2016-09-01/diagnosticsettings)
