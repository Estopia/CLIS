using '../main.bicep'

// Illustrative only: not production deployment-ready or approved sizing.
// Values are needed only before a separately authorised future deployment.
param apiImage = readEnvironmentVariable('CLIS_API_IMAGE')
param workerImage = readEnvironmentVariable('CLIS_WORKER_IMAGE')
param sqlAdminGroupName = readEnvironmentVariable('CLIS_SQL_ADMIN_GROUP_NAME')
param sqlAdminGroupObjectId = readEnvironmentVariable('CLIS_SQL_ADMIN_GROUP_OBJECT_ID')

param environment = 'prod'
param location = 'westeurope'
param regionCode = 'weu'
param projectName = 'clis'
param tags = { purpose: 'bootstrap', sizing: 'illustrative' }
param sqlSku = { name: 'S1', tier: 'Standard', capacity: 20 }
param sqlMaxSizeBytes = 268435456000
param serviceBusSku = 'Standard'
param acrSku = 'Standard'
param logRetentionDays = 30
param logDailyCapGb = 1
param apiResources = { cpu: '1', memory: '2Gi' }
param workerResources = { cpu: '0.5', memory: '1Gi' }
param apiMinReplicas = 1
param apiMaxReplicas = 3
param workerMinReplicas = 1
param workerMaxReplicas = 1
param apiExternalIngress = false
param enableFhir = false
