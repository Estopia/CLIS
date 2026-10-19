targetScope = 'resourceGroup'

type workloadIdentity = { id: string, clientId: string, principalId: string }

@export()
@discriminator('cpu')
type containerResources =
  | {
    cpu: '0.25'
    memory: '0.5Gi'
  }
  | {
    cpu: '0.5'
    memory: '1Gi'
  }
  | {
    cpu: '1'
    memory: '2Gi'
  }
  | {
    cpu: '2'
    memory: '4Gi'
  }

param apiName string
param workerName string
param location string
param tags object
param environmentId string
param registryServer string
param apiIdentity workloadIdentity
param workerIdentity workloadIdentity

@minLength(1)
param apiImage string

@minLength(1)
param workerImage string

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

var bootstrapEnvironment = [
  { name: 'ASPNETCORE_HTTP_PORTS', value: '8080' }
  { name: 'Persistence__Enabled', value: 'false' }
  { name: 'Observability__Enabled', value: 'false' }
  { name: 'Messaging__Enabled', value: 'false' }
]

resource api 'Microsoft.App/containerApps@2026-07-01' = {
  name: apiName
  location: location
  tags: tags
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: { '${apiIdentity.id}': {} }
  }
  properties: {
    environmentId: environmentId
    workloadProfileName: 'Consumption'
    configuration: {
      activeRevisionsMode: 'Single'
      ingress: {
        external: apiExternalIngress
        allowInsecure: false
        targetPort: 8080
        transport: 'http'
      }
      registries: [
        { server: registryServer, identity: apiIdentity.id }
      ]
    }
    template: {
      containers: [
        {
          name: 'api'
          image: apiImage
          env: concat(bootstrapEnvironment, [
            { name: 'AZURE_CLIENT_ID', value: apiIdentity.clientId }
          ])
          resources: { cpu: json(apiResources.cpu), memory: apiResources.memory }
          probes: [
            {
              type: 'Startup'
              httpGet: { path: '/health', port: 8080, scheme: 'HTTP' }
              periodSeconds: 5
              failureThreshold: 30
            }
            {
              type: 'Liveness'
              httpGet: { path: '/health', port: 8080, scheme: 'HTTP' }
              periodSeconds: 30
              failureThreshold: 3
            }
            {
              type: 'Readiness'
              httpGet: { path: '/health', port: 8080, scheme: 'HTTP' }
              periodSeconds: 10
              failureThreshold: 3
            }
          ]
        }
      ]
      scale: { minReplicas: apiMinReplicas, maxReplicas: apiMaxReplicas }
    }
  }
}

resource worker 'Microsoft.App/containerApps@2026-07-01' = {
  name: workerName
  location: location
  tags: tags
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: { '${workerIdentity.id}': {} }
  }
  properties: {
    environmentId: environmentId
    workloadProfileName: 'Consumption'
    configuration: {
      activeRevisionsMode: 'Single'
      registries: [
        { server: registryServer, identity: workerIdentity.id }
      ]
    }
    template: {
      containers: [
        {
          name: 'worker'
          image: workerImage
          env: concat(bootstrapEnvironment, [
            { name: 'AZURE_CLIENT_ID', value: workerIdentity.clientId }
          ])
          resources: { cpu: json(workerResources.cpu), memory: workerResources.memory }
        }
      ]
      scale: { minReplicas: workerMinReplicas, maxReplicas: workerMaxReplicas }
    }
  }
}

output apiId string = api.id
output workerId string = worker.id
