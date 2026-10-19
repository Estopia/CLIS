using '../main.bicep'

// Illustrative sizing, not an approved environment or deployment instruction.
// Values are needed only before a separately authorised future deployment.
param apiImage = readEnvironmentVariable('CLIS_API_IMAGE')
param workerImage = readEnvironmentVariable('CLIS_WORKER_IMAGE')
param sqlAdminGroupName = readEnvironmentVariable('CLIS_SQL_ADMIN_GROUP_NAME')
param sqlAdminGroupObjectId = readEnvironmentVariable('CLIS_SQL_ADMIN_GROUP_OBJECT_ID')

param environment = 'staging'
param location = 'westeurope'
param regionCode = 'weu'
param projectName = 'clis'
param tags = { purpose: 'bootstrap', sizing: 'illustrative' }
param sqlSku = { name: 'S0', tier: 'Standard', capacity: 10 }
param sqlMaxSizeBytes = 268435456000
param serviceBusSku = 'Standard'
param acrSku = 'Standard'
param logRetentionDays = 30
param logDailyCapGb = 1
param apiResources = { cpu: '0.5', memory: '1Gi' }
param workerResources = { cpu: '0.5', memory: '1Gi' }
param apiMinReplicas = 0
param apiMaxReplicas = 2
param workerMinReplicas = 1
param workerMaxReplicas = 1
param apiExternalIngress = false
param enableFhir = false
