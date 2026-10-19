import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { test } from 'node:test';
import {
  checkSafety,
  checkModule,
  checkInfrastructure,
} from '../../scripts/check-infrastructure.mjs';

const template = (resource) => ({ resources: [resource] });
const safeResource = {
  type: 'Microsoft.ManagedIdentity/userAssignedIdentities',
  apiVersion: '2024-11-30',
  name: 'syntax-fixture',
};

test('stable declarative identity is accepted', () => {
  assert.doesNotThrow(() => checkSafety(template(safeResource)));
  assert.doesNotThrow(() =>
    checkSafety({ languageVersion: '2.0', resources: { identity: safeResource } }),
  );
});

test('preview APIs are rejected, including nested templates', () => {
  const preview = { ...safeResource, apiVersion: '2025-01-01-preview' };
  assert.throws(() => checkSafety(template(preview)), /stable API/);
  assert.throws(
    () =>
      checkSafety(
        template({
          type: 'Microsoft.Resources/deployments',
          apiVersion: '2025-04-01',
          properties: { template: template(preview) },
        }),
      ),
    /stable API/,
  );
});

test('passwords, shared key lookup, Graph and privileged roles are rejected', () => {
  for (const resource of [
    { ...safeResource, properties: { administratorLoginPassword: 'not-a-secret' } },
    { ...safeResource, properties: { workspaceKey: "[listKeys('fixture', '2024-01-01')]" } },
    { ...safeResource, type: 'Microsoft.Graph/applications' },
    {
      ...safeResource,
      type: 'Microsoft.Authorization/roleAssignments',
      properties: { roleDefinitionId: '8e3af657-a8ff-443c-a75c-2fe8c4bcb635' },
    },
  ]) {
    assert.throws(() => checkSafety(template(resource)));
  }
});

test('SQL module rejects password authentication and open networking', () => {
  for (const properties of [
    { publicNetworkAccess: 'Enabled', minimalTlsVersion: '1.2' },
    { publicNetworkAccess: 'Disabled', minimalTlsVersion: '1.0' },
  ]) {
    assert.throws(() =>
      checkModule(
        'sql',
        template({
          type: 'Microsoft.Sql/servers',
          apiVersion: '2025-01-01',
          properties,
        }),
      ),
    );
  }
});

test('container module rejects a Worker with ingress', () => {
  assert.throws(() =>
    checkModule(
      'container-apps',
      template({
        type: 'Microsoft.App/containerApps',
        apiVersion: '2026-07-01',
        name: "[parameters('workerName')]",
        properties: { configuration: { ingress: { external: true } } },
      }),
    ),
  );
});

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
  'health-data-services',
];

const compiled = async (name) =>
  JSON.parse(
    await readFile(new URL(`../../.artifacts/bicep/modules/${name}.json`, import.meta.url), 'utf8'),
  );
const findResource = (document, type) =>
  Object.values(document.resources).find((resource) => resource.type === type);

for (const name of moduleNames) {
  test(`${name}: compiled resource contract is accepted`, async () => {
    checkModule(name, await compiled(name));
  });
}

test('main and four environment parameter contracts are accepted', async () => {
  const result = await checkInfrastructure();
  assert.equal(result.modules, 10);
  assert.equal(result.templates, 11);
  assert.equal(result.parameters, 4);
  assert.equal(result.standaloneResources, 24);
  assert.equal(result.baselineResourcesWhenFhirDisabled, 22);
});

const securityMutations = [
  [
    'monitoring',
    'Microsoft.OperationalInsights/workspaces',
    (resource) => {
      resource.properties.features.disableLocalAuth = false;
    },
  ],
  [
    'container-registry',
    'Microsoft.ContainerRegistry/registries',
    (resource) => {
      resource.properties.adminUserEnabled = true;
    },
  ],
  [
    'container-registry',
    'Microsoft.Authorization/roleAssignments',
    (resource) => {
      delete resource.scope;
    },
  ],
  [
    'container-apps-environment',
    'Microsoft.App/managedEnvironments',
    (resource) => {
      resource.properties.appLogsConfiguration.destination = 'log-analytics';
    },
  ],
  [
    'container-apps',
    'Microsoft.App/containerApps',
    (resource) => {
      resource.properties.configuration.ingress.allowInsecure = true;
    },
  ],
  [
    'sql',
    'Microsoft.Sql/servers',
    (resource) => {
      resource.properties.publicNetworkAccess = 'Enabled';
    },
  ],
  [
    'sql',
    'Microsoft.Sql/servers',
    (resource) => {
      resource.properties.administrators.azureADOnlyAuthentication = false;
    },
  ],
  [
    'storage',
    'Microsoft.Storage/storageAccounts',
    (resource) => {
      resource.properties.allowSharedKeyAccess = true;
    },
  ],
  [
    'storage',
    'Microsoft.Storage/storageAccounts/blobServices',
    (resource) => {
      resource.properties.isVersioningEnabled = false;
    },
  ],
  [
    'service-bus',
    'Microsoft.ServiceBus/namespaces',
    (resource) => {
      resource.properties.disableLocalAuth = false;
    },
  ],
  [
    'key-vault',
    'Microsoft.KeyVault/vaults',
    (resource) => {
      resource.properties.enablePurgeProtection = false;
    },
  ],
  [
    'health-data-services',
    'Microsoft.HealthcareApis/workspaces/fhirservices',
    (resource) => {
      resource.properties.corsConfiguration.origins = ['*'];
    },
  ],
  [
    'health-data-services',
    'Microsoft.HealthcareApis/workspaces/fhirservices',
    (resource) => {
      resource.properties.authenticationConfiguration.audience =
        "[format('https://{0}.fhir.azurehealthcareapis.com', parameters('fhirName'))]";
    },
  ],
];

for (const [index, [name, resourceType, mutate]] of securityMutations.entries()) {
  test(`${name}: rejects insecure mutation ${index + 1}`, async () => {
    const document = await compiled(name);
    mutate(findResource(document, resourceType));
    assert.throws(() => checkModule(name, document));
  });
}

test('Worker ingress, missing queues and unrecognised modules are rejected', async () => {
  const document = await compiled('container-apps');
  const worker = Object.values(document.resources).find((resource) =>
    resource.name.includes('workerName'),
  );
  worker.properties.configuration.ingress = { external: true };
  assert.throws(() => checkModule('container-apps', document), /Worker must not expose ingress/);
  const bus = await compiled('service-bus');
  bus.resources.pop();
  assert.throws(() => checkModule('service-bus', bus));
  assert.throws(() => checkModule('unrecognised', template(safeResource)), /Unexpected module/);
});
