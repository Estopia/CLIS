targetScope = 'resourceGroup'

param apiName string
param workerName string
param location string
param tags object

resource api 'Microsoft.ManagedIdentity/userAssignedIdentities@2024-11-30' = {
  name: apiName
  location: location
  tags: tags
}

resource worker 'Microsoft.ManagedIdentity/userAssignedIdentities@2024-11-30' = {
  name: workerName
  location: location
  tags: tags
}

output api object = {
  id: api.id
  clientId: api.properties.clientId
  principalId: api.properties.principalId
}

output worker object = {
  id: worker.id
  clientId: worker.properties.clientId
  principalId: worker.properties.principalId
}
