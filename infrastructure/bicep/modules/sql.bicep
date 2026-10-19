targetScope = 'resourceGroup'

param serverName string
param databaseName string
param location string
param tags object

@minLength(1)
param adminGroupName string

@minLength(36)
@maxLength(36)
param adminGroupObjectId string

param sku { name: string, tier: string, capacity: int } = {
  name: 'Basic'
  tier: 'Basic'
  capacity: 5
}

@minValue(2147483648)
param maxSizeBytes int = 2147483648

resource server 'Microsoft.Sql/servers@2025-01-01' = {
  name: serverName
  location: location
  tags: tags
  properties: {
    version: '12.0'
    minimalTlsVersion: '1.2'
    publicNetworkAccess: 'Disabled'
    restrictOutboundNetworkAccess: 'Enabled'
    administrators: {
      administratorType: 'ActiveDirectory'
      principalType: 'Group'
      azureADOnlyAuthentication: true
      login: adminGroupName
      sid: adminGroupObjectId
      tenantId: tenant().tenantId
    }
  }
}

resource database 'Microsoft.Sql/servers/databases@2025-01-01' = {
  parent: server
  name: databaseName
  location: location
  tags: tags
  sku: sku
  properties: {
    maxSizeBytes: maxSizeBytes
    collation: 'SQL_Latin1_General_CP1_CI_AS'
    zoneRedundant: false
    requestedBackupStorageRedundancy: 'Local'
  }
}

output serverId string = server.id
output databaseId string = database.id
output fullyQualifiedDomainName string = server.properties.fullyQualifiedDomainName
