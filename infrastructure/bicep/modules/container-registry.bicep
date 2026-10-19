targetScope = 'resourceGroup'

param name string
param location string
param tags object
param apiPrincipalId string
param workerPrincipalId string

@allowed(['Basic', 'Standard', 'Premium'])
param sku string = 'Basic'

var pullRoleId = subscriptionResourceId(
  'Microsoft.Authorization/roleDefinitions',
  '7f951dda-4ed3-4680-a7ca-43fe172d538d'
)

resource registry 'Microsoft.ContainerRegistry/registries@2025-11-01' = {
  name: name
  location: location
  tags: tags
  sku: { name: sku }
  properties: {
    adminUserEnabled: false
    anonymousPullEnabled: false
    dataEndpointEnabled: false
  }
}

resource apiPull 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(registry.id, apiPrincipalId, pullRoleId)
  scope: registry
  properties: {
    roleDefinitionId: pullRoleId
    principalId: apiPrincipalId
    principalType: 'ServicePrincipal'
  }
}

resource workerPull 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(registry.id, workerPrincipalId, pullRoleId)
  scope: registry
  properties: {
    roleDefinitionId: pullRoleId
    principalId: workerPrincipalId
    principalType: 'ServicePrincipal'
  }
}

output id string = registry.id
output loginServer string = registry.properties.loginServer
output pullAssignmentsReady array = [apiPull.id, workerPull.id]
