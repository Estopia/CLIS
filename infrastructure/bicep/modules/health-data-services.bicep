targetScope = 'resourceGroup'

param workspaceName string
param fhirName string
param location string
param tags object

resource workspace 'Microsoft.HealthcareApis/workspaces@2024-03-31' = {
  name: workspaceName
  location: location
  tags: tags
  properties: { publicNetworkAccess: 'Disabled' }
}

resource fhir 'Microsoft.HealthcareApis/workspaces/fhirservices@2024-03-31' = {
  parent: workspace
  name: fhirName
  location: location
  tags: tags
  kind: 'fhir-R4'
  properties: {
    publicNetworkAccess: 'Disabled'
    authenticationConfiguration: {
      authority: '${environment().authentication.loginEndpoint}${tenant().tenantId}'
      audience: 'https://${workspaceName}-${fhirName}.fhir.azurehealthcareapis.com'
      smartProxyEnabled: false
    }
    corsConfiguration: {
      origins: []
      headers: []
      methods: []
      allowCredentials: false
      maxAge: 0
    }
    resourceVersionPolicyConfiguration: { default: 'versioned-update' }
  }
}

output workspaceId string = workspace.id
output fhirId string = fhir.id
