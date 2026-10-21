targetScope = 'resourceGroup'

param name string
param location string
param tags object

@description('Only the API identity may wrap and unwrap; the Worker is deliberately not granted this.')
param apiPrincipalId string

var cryptoRoleId = subscriptionResourceId(
  'Microsoft.Authorization/roleDefinitions',
  'e147488a-f6f5-4113-8e2d-b22465e65bf6'
)

resource vault 'Microsoft.KeyVault/vaults@2025-05-01' = {
  name: name
  location: location
  tags: tags
  properties: {
    tenantId: tenant().tenantId
    sku: { family: 'A', name: 'standard' }
    enableRbacAuthorization: true
    enableSoftDelete: true
    softDeleteRetentionInDays: 90
    enablePurgeProtection: true
    enabledForDeployment: false
    enabledForDiskEncryption: false
    enabledForTemplateDeployment: false
    publicNetworkAccess: 'Disabled'
    networkAcls: { defaultAction: 'Deny', bypass: 'None', ipRules: [], virtualNetworkRules: [] }
  }
}

// The vault holds only the access-store wrapping key, so the role at vault scope reaches nothing else.
resource apiCrypto 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(vault.id, apiPrincipalId, cryptoRoleId)
  scope: vault
  properties: {
    roleDefinitionId: cryptoRoleId
    principalId: apiPrincipalId
    principalType: 'ServicePrincipal'
  }
}

output id string = vault.id
