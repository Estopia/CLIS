import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import { resolve } from 'node:path';

const root = fileURLToPath(new URL('../', import.meta.url));
const moduleNames = [
  'identities',
  'monitoring',
  'container-registry',
  'container-apps-environment',
  'container-apps',
  'sql',
  'storage',
  'service-bus',
  'key-vault',
  'network',
  'health-data-services',
];
const acrPull = '7f951dda-4ed3-4680-a7ca-43fe172d538d';
const keyVaultCryptoServiceEncryptionUser = 'e147488a-f6f5-4113-8e2d-b22465e65bf6';

function visit(value, callback) {
  callback(value);
  if (value && typeof value === 'object') {
    for (const child of Object.values(value)) visit(child, callback);
  }
}

function resources(template) {
  const result = [];
  visit(template, (value) => {
    if (value && typeof value === 'object' && typeof value.type === 'string' && value.apiVersion)
      result.push(value);
  });
  return result;
}

function ofType(template, type) {
  return resources(template).filter(
    (resource) => resource.type.toLowerCase() === type.toLowerCase(),
  );
}

function one(template, type) {
  const matches = ofType(template, type);
  assert.equal(matches.length, 1, `Expected exactly one ${type}`);
  return matches[0];
}

export function checkSafety(template) {
  for (const resource of Object.values(template.resources ?? {})) {
    assert.match(resource.apiVersion, /^\d{4}-\d{2}-\d{2}$/, `Use a stable API: ${resource.type}`);
    assert.ok(
      !/Microsoft.Graph|resourceGroups|deploymentScripts/i.test(resource.type),
      `Forbidden resource: ${resource.type}`,
    );
    if (resource.type === 'Microsoft.Authorization/roleAssignments') {
      const reference = /^\[variables\('([^']+)'\)\]$/.exec(resource.properties.roleDefinitionId);
      const roleDefinition = reference
        ? template.variables?.[reference[1]]
        : resource.properties.roleDefinitionId;
      assert.ok(
        roleDefinition?.includes(acrPull) ||
          roleDefinition?.includes(keyVaultCryptoServiceEncryptionUser),
        'Only intentional registry AcrPull and vault wrapping-key crypto grants are enabled',
      );
      assert.equal(resource.properties.principalType, 'ServicePrincipal');
      assert.ok(resource.scope, 'RBAC must have resource scope');
      assert.match(resource.name, /guid\(/, 'RBAC names must be deterministic');
    }
    if (resource.properties?.template) checkSafety(resource.properties.template);
  }
  visit(template, (value) => {
    if (typeof value === 'string')
      assert.doesNotMatch(value, /listKeys\s*\(|listAccountSas\s*\(|listServiceSas\s*\(/i);
    if (value && typeof value === 'object') {
      for (const key of Object.keys(value)) {
        assert.doesNotMatch(
          key,
          /^(administratorLoginPassword|password|passwordSecretRef|clientSecret|sharedKey|workspaceKey)$/i,
        );
      }
    }
  });
}

export function checkModule(name, template) {
  checkSafety(template);
  if (name === 'identities') {
    assert.equal(ofType(template, 'Microsoft.ManagedIdentity/userAssignedIdentities').length, 2);
    for (const identity of ['api', 'worker']) {
      assert.deepEqual(Object.keys(template.outputs[identity].value).sort(), [
        'clientId',
        'id',
        'principalId',
      ]);
    }
  } else if (name === 'monitoring') {
    const workspace = one(template, 'Microsoft.OperationalInsights/workspaces');
    assert.equal(workspace.properties.sku.name, 'PerGB2018');
    assert.equal(workspace.properties.retentionInDays, "[parameters('retentionDays')]");
    assert.equal(template.parameters.retentionDays.defaultValue, 30);
    assert.ok(template.parameters.dailyCapGb.minValue > 0);
    assert.ok(workspace.properties.workspaceCapping.dailyQuotaGb);
    assert.equal(workspace.properties.features.disableLocalAuth, true);
    assert.equal(one(template, 'Microsoft.Insights/components').properties.DisableLocalAuth, true);
    assert.ok(one(template, 'Microsoft.Insights/components').properties.WorkspaceResourceId);
  } else if (name === 'container-registry') {
    const registry = one(template, 'Microsoft.ContainerRegistry/registries');
    assert.equal(registry.properties.adminUserEnabled, false);
    assert.equal(registry.properties.anonymousPullEnabled, false);
    assert.deepEqual(template.parameters.sku.allowedValues, ['Basic', 'Standard', 'Premium']);
    const assignments = ofType(template, 'Microsoft.Authorization/roleAssignments');
    assert.equal(assignments.length, 2);
    assert.ok(assignments.every((assignment) => assignment.scope.includes("parameters('name')")));
    assert.ok(template.outputs.pullAssignmentsReady);
  } else if (name === 'container-apps-environment') {
    const environment = one(template, 'Microsoft.App/managedEnvironments');
    assert.equal(environment.properties.vnetConfiguration.internal, true);
    assert.equal(
      environment.properties.vnetConfiguration.infrastructureSubnetId,
      "[parameters('infrastructureSubnetId')]",
    );
    assert.equal(environment.properties.appLogsConfiguration.destination, 'azure-monitor');
    assert.deepEqual(environment.properties.workloadProfiles, [
      { name: 'Consumption', workloadProfileType: 'Consumption' },
    ]);
    const diagnostic = one(template, 'Microsoft.Insights/diagnosticSettings');
    assert.ok(diagnostic.properties.workspaceId);
    assert.deepEqual(diagnostic.properties.logs.map((log) => log.category).sort(), [
      'ContainerAppConsoleLogs',
      'ContainerAppSystemLogs',
    ]);
    assert.ok(diagnostic.properties.logs.every((log) => log.enabled));
  } else if (name === 'container-apps') {
    const apps = ofType(template, 'Microsoft.App/containerApps');
    assert.equal(apps.length, 2);
    const api = apps.find((app) => app.name.includes('apiName'));
    const worker = apps.find((app) => app.name.includes('workerName'));
    assert.ok(api && worker, 'Separate API and Worker required');
    assert.equal(api.properties.configuration.ingress.allowInsecure, false);
    assert.equal(
      api.properties.configuration.ingress.external,
      "[parameters('apiExternalIngress')]",
    );
    assert.equal(template.parameters.apiExternalIngress.defaultValue, false);
    assert.equal(api.properties.configuration.ingress.targetPort, 8080);
    assert.equal(
      worker.properties.configuration.ingress,
      undefined,
      'Worker must not expose ingress',
    );
    for (const app of apps) {
      assert.equal(app.identity.type, 'UserAssigned');
      assert.equal(app.properties.workloadProfileName, 'Consumption');
      assert.equal(app.properties.configuration.dapr, undefined);
      assert.equal(app.properties.configuration.secrets, undefined);
      assert.equal(app.properties.template.scale.rules, undefined);
      assert.ok(app.properties.template.containers[0].image.includes('Image'));
      assert.ok(app.properties.configuration.registries[0].identity);
    }
    assert.ok(template.parameters.workerMinReplicas.minValue >= 1);
    const probes = api.properties.template.containers[0].probes;
    assert.deepEqual(probes.map((probe) => probe.type).sort(), [
      'Liveness',
      'Readiness',
      'Startup',
    ]);
    assert.ok(
      probes.every((probe) => probe.httpGet.path === '/health' && probe.httpGet.port === 8080),
    );
  } else if (name === 'sql') {
    const server = one(template, 'Microsoft.Sql/servers');
    assert.equal(server.properties.publicNetworkAccess, 'Disabled');
    assert.equal(server.properties.minimalTlsVersion, '1.2');
    assert.equal(server.properties.administrators.azureADOnlyAuthentication, true);
    assert.equal(server.properties.administrators.principalType, 'Group');
    assert.equal(server.properties.administrators.tenantId, '[tenant().tenantId]');
    assert.equal(ofType(template, 'Microsoft.Sql/servers/firewallRules').length, 0);
    const database = one(template, 'Microsoft.Sql/servers/databases');
    assert.equal(template.parameters.sku.defaultValue.name, 'Basic');
    assert.equal(template.parameters.maxSizeBytes.defaultValue, 2147483648);
    assert.ok(database.properties.maxSizeBytes);
    assert.equal(database.properties.zoneRedundant, false);
  } else if (name === 'storage') {
    const account = one(template, 'Microsoft.Storage/storageAccounts');
    assert.equal(account.kind, 'StorageV2');
    assert.equal(account.properties.supportsHttpsTrafficOnly, true);
    assert.equal(account.properties.minimumTlsVersion, 'TLS1_2');
    assert.equal(account.properties.allowBlobPublicAccess, false);
    assert.equal(account.properties.allowSharedKeyAccess, false);
    assert.equal(account.properties.publicNetworkAccess, 'Disabled');
    assert.equal(account.properties.networkAcls.defaultAction, 'Deny');
    assert.equal(account.properties.networkAcls.bypass, 'None');
    assert.deepEqual(account.properties.networkAcls.ipRules, []);
    assert.deepEqual(account.properties.networkAcls.virtualNetworkRules, []);
    const blob = one(template, 'Microsoft.Storage/storageAccounts/blobServices');
    assert.equal(blob.properties.isVersioningEnabled, true);
    assert.equal(blob.properties.deleteRetentionPolicy.enabled, true);
    assert.equal(blob.properties.containerDeleteRetentionPolicy.enabled, true);
    const containers = ofType(
      template,
      'Microsoft.Storage/storageAccounts/blobServices/containers',
    );
    assert.equal(containers.length, 2);
    assert.ok(containers.some((container) => container.name.includes('reports')));
    assert.ok(containers.some((container) => container.name.includes('attachments')));
    assert.ok(containers.every((container) => container.properties.publicAccess === 'None'));
    assert.equal(ofType(template, 'Microsoft.Authorization/roleAssignments').length, 0);
  } else if (name === 'service-bus') {
    const bus = one(template, 'Microsoft.ServiceBus/namespaces');
    assert.equal(bus.properties.disableLocalAuth, true);
    assert.equal(bus.properties.minimumTlsVersion, '1.2');
    assert.equal(template.parameters.sku.defaultValue, 'Basic');
    assert.equal(bus.properties.publicNetworkAccess, 'Enabled');
    const queues = ofType(template, 'Microsoft.ServiceBus/namespaces/queues');
    assert.equal(queues.length, 3);
    for (const queueName of ['analyzer-events', 'integration-events', 'notifications']) {
      const queue = queues.find((candidate) => candidate.name.includes(queueName));
      assert.ok(queue, `Missing ${queueName}`);
      assert.equal(queue.properties.enablePartitioning, false);
      assert.equal(queue.properties.requiresDuplicateDetection, false);
      assert.equal(queue.properties.requiresSession, false);
    }
    assert.equal(
      resources(template).length,
      4,
      'No topics, data grants or Premium-only network rules',
    );
  } else if (name === 'key-vault') {
    const vault = one(template, 'Microsoft.KeyVault/vaults');
    assert.equal(vault.properties.enableRbacAuthorization, true);
    assert.equal(vault.properties.enableSoftDelete, true);
    assert.equal(vault.properties.enablePurgeProtection, true);
    assert.equal(vault.properties.publicNetworkAccess, 'Disabled');
    assert.equal(vault.properties.networkAcls.defaultAction, 'Deny');
    assert.equal(vault.properties.networkAcls.bypass, 'None');
    assert.ok(vault.properties.softDeleteRetentionInDays >= 7);
    const grant = one(template, 'Microsoft.Authorization/roleAssignments');
    const variableName = /^\[variables\('([^']+)'\)\]$/.exec(
      grant.properties.roleDefinitionId,
    )?.[1];
    assert.ok(
      template.variables?.[variableName]?.includes(keyVaultCryptoServiceEncryptionUser),
      'The only vault grant is the wrapping-key crypto role',
    );
    assert.match(grant.properties.principalId, /apiPrincipalId/, 'Only the API identity');
    assert.equal(
      resources(template).length,
      2,
      'Vault and one grant; no secrets or keys in the template',
    );
  } else if (name === 'network') {
    const endpoints = ofType(template, 'Microsoft.Network/privateEndpoints');
    assert.equal(endpoints.length, 2, 'Only the Key Vault and SQL private endpoints');
    assert.equal(ofType(template, 'Microsoft.Network/privateDnsZones').length, 2);
    assert.match(template.variables.keyVaultZone, /privatelink.*vaultcore/);
    assert.match(template.variables.sqlZone, /privatelink.*sqlServerHostname/);
    assert.equal(ofType(template, 'Microsoft.Network/virtualNetworks').length, 1);
    assert.equal(ofType(template, 'Microsoft.Network/publicIPAddresses').length, 0);
    assert.equal(ofType(template, 'Microsoft.Network/natGateways').length, 0);
    const subnets = one(template, 'Microsoft.Network/virtualNetworks').properties.subnets;
    assert.deepEqual(subnets.map((subnet) => subnet.name).sort(), ['apps', 'endpoints']);
    assert.equal(
      subnets.find((subnet) => subnet.name === 'apps').properties.delegations[0].properties
        .serviceName,
      'Microsoft.App/environments',
    );
    assert.equal(
      subnets.find((subnet) => subnet.name === 'endpoints').properties
        .privateEndpointNetworkPolicies,
      'Disabled',
    );
    assert.equal(resources(template).length, 9);
  } else if (name === 'health-data-services') {
    assert.equal(
      one(template, 'Microsoft.HealthcareApis/workspaces').properties.publicNetworkAccess,
      'Disabled',
    );
    const fhir = one(template, 'Microsoft.HealthcareApis/workspaces/fhirservices');
    assert.equal(fhir.kind, 'fhir-R4');
    assert.equal(fhir.properties.publicNetworkAccess, 'Disabled');
    assert.equal(fhir.properties.resourceVersionPolicyConfiguration.default, 'versioned-update');
    assert.deepEqual(fhir.properties.corsConfiguration.origins, []);
    assert.equal(fhir.properties.corsConfiguration.allowCredentials, false);
    assert.ok(fhir.properties.authenticationConfiguration.authority.includes('tenant().tenantId'));
    assert.equal(
      fhir.properties.authenticationConfiguration.audience,
      "[format('https://{0}-{1}.fhir.azurehealthcareapis.com', parameters('workspaceName'), parameters('fhirName'))]",
    );
    assert.equal(resources(template).length, 2, 'No FHIR grants before a consumer exists');
  } else {
    assert.fail(`Unexpected module ${name}`);
  }
}

export async function checkInfrastructure() {
  const readJson = async (file) =>
    JSON.parse(await readFile(resolve(root, '.artifacts/bicep', file), 'utf8'));
  let standaloneResources = 0;
  for (const name of moduleNames) {
    const template = await readJson(`modules/${name}.json`);
    checkModule(name, template);
    standaloneResources += resources(template).length;
  }
  const main = await readJson('main.json');
  checkSafety(main);
  const deployments = ofType(main, 'Microsoft.Resources/deployments');
  assert.equal(deployments.length, 11);
  for (const deployment of deployments)
    checkModule(deployment.name, deployment.properties.template);
  assert.equal(
    resources(main).filter((resource) => resource.type !== 'Microsoft.Resources/deployments')
      .length,
    standaloneResources,
  );
  const apps = deployments.find((deployment) => deployment.name === 'container-apps');
  const registrySymbol = Object.entries(main.resources).find(
    ([, resource]) => resource.name === 'container-registry',
  )?.[0];
  assert.ok(
    apps.dependsOn.some(
      (dependency) => dependency === registrySymbol || dependency.includes('container-registry'),
    ),
  );
  assert.equal(
    apps.properties.parameters.apiExternalIngress.value,
    "[parameters('apiExternalIngress')]",
  );
  assert.equal(apps.properties.parameters.apiImage.value, "[parameters('apiImage')]");
  assert.equal(apps.properties.parameters.workerImage.value, "[parameters('workerImage')]");
  assert.notEqual(
    apps.properties.parameters.apiIdentity.value,
    apps.properties.parameters.workerIdentity.value,
  );
  const health = deployments.find((deployment) => deployment.name === 'health-data-services');
  assert.equal(health.condition, "[parameters('enableFhir')]");
  assert.equal(main.parameters.enableFhir.defaultValue, false);
  assert.equal(main.parameters.apiExternalIngress.defaultValue, false);
  const parameterSummaries = [];
  for (const environment of ['dev', 'test', 'staging', 'prod']) {
    const { parameters } = await readJson(`environments/${environment}.json`);
    assert.equal(parameters.environment.value, environment);
    assert.equal(parameters.enableFhir.value, false);
    assert.equal(parameters.apiExternalIngress.value, false);
    assert.ok(parameters.workerMinReplicas.value >= 1);
    assert.ok(parameters.apiMinReplicas.value <= parameters.apiMaxReplicas.value);
    assert.ok(parameters.workerMinReplicas.value <= parameters.workerMaxReplicas.value);
    const sizingPairs = new Map([
      ['0.25', '0.5Gi'],
      ['0.5', '1Gi'],
      ['1', '2Gi'],
      ['2', '4Gi'],
    ]);
    for (const appResources of ['apiResources', 'workerResources']) {
      assert.equal(
        sizingPairs.get(parameters[appResources].value.cpu),
        parameters[appResources].value.memory,
      );
    }
    if (environment === 'dev') {
      assert.equal(parameters.sqlSku.value.name, 'Basic');
      assert.equal(parameters.sqlMaxSizeBytes.value, 2147483648);
      assert.equal(parameters.serviceBusSku.value, 'Basic');
      assert.equal(parameters.apiMinReplicas.value, 0);
      assert.equal(parameters.apiMaxReplicas.value, 1);
      assert.equal(parameters.workerMinReplicas.value, 1);
      assert.equal(parameters.workerMaxReplicas.value, 1);
    }
    assert.match(
      parameters.sqlAdminGroupObjectId.value,
      /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/i,
    );
    assert.equal(parameters.sqlAdminGroupName.value, 'SYNTAX-FIXTURE-NOT-AN-ENTRA-GROUP');
    for (const image of ['apiImage', 'workerImage'])
      assert.match(parameters[image].value, /^example\.invalid\/syntax-fixture\//);
    parameterSummaries.push({ environment, fhirEnabled: false });
  }
  return {
    modules: moduleNames.length,
    templates: 11,
    parameters: parameterSummaries.length,
    standaloneResources,
    mainResourcesIncludingModuleDeployments: standaloneResources + 10,
    baselineResourcesWhenFhirDisabled: standaloneResources - 2,
  };
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  try {
    console.log(JSON.stringify(await checkInfrastructure(), null, 2));
  } catch (error) {
    console.error(`Infrastructure invariants failed: ${error.message}`);
    process.exitCode = 1;
  }
}
