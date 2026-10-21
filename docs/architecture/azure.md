# Azure Architecture Definitions

Azure is the planned hosting platform, not a deployed environment. The current permission is **infrastructure code only**. This bootstrap does not create or modify Azure resources. Do not authenticate, inspect accounts/subscriptions, create resources or Entra objects, deploy, run what-if/remote validation or publish containers.

The Bicep root is resource-group scoped and uses local modules. A future authorised operator must supply an existing resource-group context; resource-group creation is not part of this repository's bootstrap. [Local tooling notes](../../infrastructure/bicep/README.md) describe compilation, naming and parameters.

## Module Map

All ten modules below describe intended resources and controls. Declarations and successful compilation do not prove provisioning, runtime access or production security.

| Bicep module                       | Resources and boundary                                                                                                                                                                                                                                                      |
| ---------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `identities.bicep`                 | Separate API and Worker user-assigned managed identities; outputs resource/client/principal IDs for narrowly scoped assignments. No Entra app registrations or directory objects are created by tooling.                                                                    |
| `monitoring.bicep`                 | Log Analytics workspace, workspace-linked Application Insights and diagnostic routing. Retention/ingestion caps are configurable; a 30-day development baseline is not a clinical record-retention policy. Application telemetry export stays disabled locally.             |
| `container-registry.bicep`         | Azure Container Registry (ACR), admin credentials disabled. API/Worker identities receive registry-scoped `AcrPull`, not push or Owner access. Image-pull dependencies must include the role assignments.                                                                   |
| `container-apps-environment.bicep` | Azure Container Apps Consumption environment and monitoring boundary. No production virtual network is implied by this baseline.                                                                                                                                            |
| `container-apps.bicep`             | API and Worker apps. API uses HTTPS-only, internal-by-default ingress and `/health` probes on port 8080. Worker has no ingress. Required external image references and managed identity replace registry passwords.                                                         |
| `sql.bicep`                        | Azure SQL logical server and database with Entra-only administration, TLS 1.2 or later, no SQL password fallback or allow-all firewall, public access disabled. An authorised administrator group and future private access/data-plane grants remain external requirements. |
| `storage.bicep`                    | StorageV2 account and private `reports`/`attachments` blob containers; HTTPS, TLS 1.2 or later, no anonymous blobs/shared-key access, deletion/version protection and restricted network defaults. Scope data permissions to actual workload need.                          |
| `service-bus.bicep`                | Namespace and exactly `analyzer-events`, `integration-events`, `notifications` queues. SAS/local authentication disabled; narrowly scoped sender/receiver roles, not Data Owner. No consumers, topics, subscriptions or rules.                                              |
| `key-vault.bicep`                  | RBAC-enabled Key Vault with soft deletion, purge protection and restricted network defaults. No secret/key values, fake container secret references or unneeded secrets-reader permissions.                                                                                 |
| `health-data-services.bicep`       | Optional Azure Health Data Services workspace and FHIR R4 service, initially disabled in examples. Tenant-derived authority, no anonymous access/wildcard FHIR CORS, restricted networking and version history. No FHIR synchronisation or clinical data.                   |

## Identity and Data Access

Microsoft Entra is the future user/workload identity provider. App authentication is not implemented by a Bicep identity declaration. The local API only exposes the explicitly public bootstrap endpoints; do not expose business endpoints or approve public API ingress on that basis.

Azure role-based access control (RBAC) governs resource/control-plane operations and supported service data roles. **Azure RBAC does not create SQL contained users or database `GRANT` permissions.** A future separately authorised database step must create the appropriate users for workload identities and grant only the required database operations, through an approved network path. Neither those users nor grants are executed during bootstrap.

Role assignments belong at the narrowest useful resource/queue scope, with deterministic identifiers and separate API/Worker principals. Avoid broad Owner, contributor or data-owner grants as a shortcut. Future FHIR synchronisation needs a least-privilege data role for the implementing workload; it does not justify a FHIR administrator or Entra registration now.

## Environments, Names and Parameters

The examples cover `dev`, `test`, `staging` and `prod`. Names combine project, environment, region and resource kind where supported. ACR/storage names require normalisation and deterministic uniqueness; names are not guaranteed available by compilation. Tags carry project/environment context without patient information. The illustrative default region is `westeurope`, not a residency or capacity guarantee. The `dev` example uses `germanywestcentral` with the Container Apps environment in `francecentral` (`appsLocation`), because the main region could not create one; both are in the EU.

Parameters include location/naming/tags, API/Worker image references, SQL/Service Bus/ACR SKU, scaling and CPU/memory, optional FHIR, SQL Entra administrator display name/object ID and explicit network exposure. Environment examples obtain required administrator/image values from environment variables rather than real or all-zero identifiers. `CLIS_API_IMAGE` and `CLIS_WORKER_IMAGE` are future usable image references, not images this bootstrap builds or publishes.

`pnpm infra:build` uses a local Bicep compiler (bootstrap 0.48.1) and ignored `.artifacts` output. It supplies freshly generated synthetic administrator IDs and `example.invalid` image references only in the compiler child-process environment to check parameter syntax. These fixtures are not identities or deployable images; do not copy them into future deployment settings.

## Deferred Production Gates

- **Networking:** Private endpoints, DNS, virtual-network routing, outbound paths and operational access need a complete production design. Restricted SQL/storage/Key Vault/FHIR defaults can deliberately be unreachable until that work exists. They are not a working private topology.
- **Service Bus isolation:** Basic is a low-cost queue-only baseline; topics/subscriptions require Standard or Premium. Basic/Standard must not be described as providing Premium-only private networking features. Choose the production SKU/network posture explicitly.
- **Hosting and authentication:** API internal ingress is not proof of real authorisation. Real Entra validation, permissions, tenancy and trusted proxy boundaries need implementation and tests before external access. Web hosting is undecided; no frontend Container App or deployment pipeline is included.
- **Images and first deployment:** A usable signed/reviewed image supply chain, registry population and empty-registry first-deployment ordering require separate work and authorisation. There are no publish/deploy commands here.
- **Database/FHIR:** SQL connectivity and contained-user grants, migrations, backup/restore and data retention are future steps. FHIR is optional interoperability, not the primary SQL store; mapping/synchronisation/conflict handling is absent.
- **Edge services:** Front Door, DNS configuration and caching remain deferred. Do not infer that Redis or another cache is provisioned from the PRD's conceptual catalogue.
- **Operations:** Monitoring access, alerting, incident response, retention, cost approval and privacy/regulatory evaluations must precede real data or production use.

## Cost Considerations

SQL capacity/storage, ACR, storage operations/retention, Service Bus SKU, Container Apps execution, FHIR and log ingestion/retention can incur ongoing charges. Consumption does not mean every resource is free when idle. Example development API scaling may allow zero replicas; the enabled Worker needs at least one replica because no scaler/consumer can wake it. Production sizing is illustrative, not approved capacity.

Keep FHIR disabled until needed. Bound ingestion, retention and app scale, but do not confuse a cap with a complete budget. Future private networking and Front Door add cost and operational complexity. Obtain current regional pricing and approval before any future authorised deployment; no exact price is promised here.

## Validation Limits

Local compilation checks syntax, types and emitted templates only. It cannot establish permissions, identity existence, image availability, regional quotas, network paths, commercial suitability or certification. [Security](../security/security-model.md) and [test strategy](../testing/strategy.md) record the remaining assurance work. No Azure resources were created or modified by this documentation work.
