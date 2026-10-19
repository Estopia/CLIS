targetScope = 'resourceGroup'

param name string
param location string
param tags object

@allowed(['Basic', 'Standard', 'Premium'])
param sku string = 'Basic'

resource bus 'Microsoft.ServiceBus/namespaces@2026-01-01' = {
  name: name
  location: location
  tags: tags
  sku: sku == 'Premium' ? { name: sku, tier: sku, capacity: 1 } : { name: sku, tier: sku }
  properties: {
    disableLocalAuth: true
    minimumTlsVersion: '1.2'
    publicNetworkAccess: 'Enabled'
  }
}

resource analyzer 'Microsoft.ServiceBus/namespaces/queues@2026-01-01' = {
  parent: bus
  name: 'analyzer-events'
  properties: {
    maxSizeInMegabytes: 1024
    lockDuration: 'PT1M'
    defaultMessageTimeToLive: 'P14D'
    maxDeliveryCount: 10
    deadLetteringOnMessageExpiration: true
    enablePartitioning: false
    requiresDuplicateDetection: false
    requiresSession: false
  }
}

resource integration 'Microsoft.ServiceBus/namespaces/queues@2026-01-01' = {
  parent: bus
  name: 'integration-events'
  properties: {
    maxSizeInMegabytes: 1024
    lockDuration: 'PT1M'
    defaultMessageTimeToLive: 'P14D'
    maxDeliveryCount: 10
    deadLetteringOnMessageExpiration: true
    enablePartitioning: false
    requiresDuplicateDetection: false
    requiresSession: false
  }
}

resource notifications 'Microsoft.ServiceBus/namespaces/queues@2026-01-01' = {
  parent: bus
  name: 'notifications'
  properties: {
    maxSizeInMegabytes: 1024
    lockDuration: 'PT1M'
    defaultMessageTimeToLive: 'P14D'
    maxDeliveryCount: 10
    deadLetteringOnMessageExpiration: true
    enablePartitioning: false
    requiresDuplicateDetection: false
    requiresSession: false
  }
}

output id string = bus.id
output queueIds object = {
  analyzerEvents: analyzer.id
  integrationEvents: integration.id
  notifications: notifications.id
}
