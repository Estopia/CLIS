targetScope = 'resourceGroup'

import { containerResources } from './modules/container-apps.bicep'

@allowed(['dev', 'test', 'staging', 'prod'])
param environment string

param location string = resourceGroup().location

@description('Region of the Container Apps environment and apps; set it only when the main region lacks capacity.')
param appsLocation string = location

@description('Address space of the virtual network that hosts the apps and the private endpoints.')
param vnetAddressPrefix string = '10.20.0.0/24'
param appsSubnetPrefix string = '10.20.0.0/27'
param endpointsSubnetPrefix string = '10.20.0.64/28'

@minLength(1)
@maxLength(8)
param projectName string = 'clis'

@description('Short region label used in names; it does not select the Azure region.')
@minLength(1)
@maxLength(5)
param regionCode string = 'weu'

param tags object = {}

@description('Required real image references only before a separately authorised future deployment.')
@minLength(1)
param apiImage string

@minLength(1)
param workerImage string

@minLength(1)
param sqlAdminGroupName string

@minLength(36)
@maxLength(36)
param sqlAdminGroupObjectId string

param sqlSku { name: string, tier: string, capacity: int } = { name: 'Basic', tier: 'Basic', capacity: 5 }

@minValue(2147483648)
param sqlMaxSizeBytes int = 2147483648

@allowed(['Basic', 'Standard', 'Premium'])
param serviceBusSku string = 'Basic'

@allowed(['Basic', 'Standard', 'Premium'])
param acrSku string = 'Basic'

@allowed([30, 60, 90, 120, 180, 270, 365, 550, 730])
param logRetentionDays int = 30

@minValue(1)
@maxValue(1000)
param logDailyCapGb int = 1

@description('Keep false until real authentication, network exposure and ingress are approved.')
param apiExternalIngress bool = false

param apiResources containerResources = { cpu: '0.25', memory: '0.5Gi' }
param workerResources containerResources = { cpu: '0.25', memory: '0.5Gi' }

@minValue(0)
@maxValue(10)
param apiMinReplicas int = 0

@minValue(1)
@maxValue(10)
param apiMaxReplicas int = 1

@minValue(1)
@maxValue(10)
param workerMinReplicas int = 1

@minValue(1)
@maxValue(10)
param workerMaxReplicas int = 1

param enableFhir bool = false

var allowedCharacters = 'abcdefghijklmnopqrstuvwxyz0123456789'
var normalisedProject = join(
  map(
    filter(
      range(0, length(projectName)),
      index => contains(allowedCharacters, toLower(substring(projectName, index, 1)))
    ),
    index => toLower(substring(projectName, index, 1))
  ),
  ''
)
var normalisedRegion = join(
  map(
    filter(range(0, length(regionCode)), index => contains(allowedCharacters, toLower(substring(regionCode, index, 1)))),
    index => toLower(substring(regionCode, index, 1))
  ),
  ''
)
var projectToken = empty(normalisedProject) ? 'app' : normalisedProject
var regionToken = empty(normalisedRegion) ? 'reg' : normalisedRegion
var base = 'clis-${projectToken}-${environment}-${regionToken}'
var uniqueSuffix = take(uniqueString(resourceGroup().id, projectToken, environment, location, regionToken), 9)
var resourceTags = union(tags, { project: projectName, environment: environment, managedBy: 'bicep' })
var names = {
  apiIdentity: '${base}-api-id'
  workerIdentity: '${base}-worker-id'
  logs: '${base}-logs'
  insights: '${base}-ai'
  registry: 'clis${take(projectToken, 4)}${environment}${take(regionToken, 3)}${uniqueSuffix}'
  appEnvironment: '${base}-cae'
  vnet: '${base}-vnet'
  api: '${base}-api'
  worker: '${base}-job'
  sqlServer: '${base}-sql-${uniqueSuffix}'
  sqlDatabase: 'clis'
  storage: 'clis${take(projectToken, 4)}${take(environment, 3)}${take(regionToken, 3)}${uniqueSuffix}'
  serviceBus: '${base}-sb-${uniqueSuffix}'
  keyVault: 'clis-${environment}-${take(regionToken, 3)}-${take(uniqueSuffix, 6)}'
  healthWorkspace: '${take(base, 10)}-hds-${uniqueSuffix}'
  fhir: '${take(base, 9)}-fhir-${uniqueSuffix}'
}

module identities './modules/identities.bicep' = {
  name: 'identities'
  params: { apiName: names.apiIdentity, workerName: names.workerIdentity, location: location, tags: resourceTags }
}

module monitoring './modules/monitoring.bicep' = {
  name: 'monitoring'
  params: {
    workspaceName: names.logs
    insightsName: names.insights
    location: location
    tags: resourceTags
    retentionDays: logRetentionDays
    dailyCapGb: logDailyCapGb
  }
}

module registry './modules/container-registry.bicep' = {
  name: 'container-registry'
  params: {
    name: names.registry
    location: location
    tags: resourceTags
    sku: acrSku
    apiPrincipalId: identities.outputs.api.principalId
    workerPrincipalId: identities.outputs.worker.principalId
  }
}

module appEnvironment './modules/container-apps-environment.bicep' = {
  name: 'container-apps-environment'
  params: {
    name: names.appEnvironment
    location: appsLocation
    tags: resourceTags
    workspaceId: monitoring.outputs.workspaceId
    infrastructureSubnetId: network.outputs.appsSubnetId
  }
}

module apps './modules/container-apps.bicep' = {
  name: 'container-apps'
  params: {
    apiName: names.api
    workerName: names.worker
    location: appsLocation
    tags: resourceTags
    environmentId: appEnvironment.outputs.id
    registryServer: registry.outputs.loginServer
    apiIdentity: identities.outputs.api
    workerIdentity: identities.outputs.worker
    apiImage: apiImage
    workerImage: workerImage
    apiExternalIngress: apiExternalIngress
    apiResources: apiResources
    workerResources: workerResources
    apiMinReplicas: apiMinReplicas
    apiMaxReplicas: apiMaxReplicas
    workerMinReplicas: workerMinReplicas
    workerMaxReplicas: workerMaxReplicas
  }
}

module sql './modules/sql.bicep' = {
  name: 'sql'
  params: {
    serverName: names.sqlServer
    databaseName: names.sqlDatabase
    location: location
    tags: resourceTags
    adminGroupName: sqlAdminGroupName
    adminGroupObjectId: sqlAdminGroupObjectId
    sku: sqlSku
    maxSizeBytes: sqlMaxSizeBytes
  }
}

module storage './modules/storage.bicep' = {
  name: 'storage'
  params: { name: names.storage, location: location, tags: resourceTags }
}

module serviceBus './modules/service-bus.bicep' = {
  name: 'service-bus'
  params: { name: names.serviceBus, location: location, tags: resourceTags, sku: serviceBusSku }
}

module keyVault './modules/key-vault.bicep' = {
  name: 'key-vault'
  params: {
    name: names.keyVault
    location: location
    tags: resourceTags
    apiPrincipalId: identities.outputs.api.principalId
  }
}

module network './modules/network.bicep' = {
  name: 'network'
  params: {
    name: names.vnet
    location: appsLocation
    tags: resourceTags
    addressPrefix: vnetAddressPrefix
    appsSubnetPrefix: appsSubnetPrefix
    endpointsSubnetPrefix: endpointsSubnetPrefix
    keyVaultId: keyVault.outputs.id
    sqlServerId: sql.outputs.serverId
  }
}

module health './modules/health-data-services.bicep' = if (enableFhir) {
  name: 'health-data-services'
  params: { workspaceName: names.healthWorkspace, fhirName: names.fhir, location: location, tags: resourceTags }
}

output resourceNames object = names
output apiIdentity object = identities.outputs.api
output workerIdentity object = identities.outputs.worker
output apiAppId string = apps.outputs.apiId
output workerAppId string = apps.outputs.workerId
output registryId string = registry.outputs.id
output sqlDatabaseId string = sql.outputs.databaseId
output storageId string = storage.outputs.id
output serviceBusId string = serviceBus.outputs.id
output keyVaultId string = keyVault.outputs.id
