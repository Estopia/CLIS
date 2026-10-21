using '../main.bicep'

// Values are needed only before a separately authorised future deployment.
// infra-build.mjs supplies child-process syntax fixtures, not deployment values.
param apiImage = readEnvironmentVariable('CLIS_API_IMAGE')
param workerImage = readEnvironmentVariable('CLIS_WORKER_IMAGE')
param sqlAdminGroupName = readEnvironmentVariable('CLIS_SQL_ADMIN_GROUP_NAME')
param sqlAdminGroupObjectId = readEnvironmentVariable('CLIS_SQL_ADMIN_GROUP_OBJECT_ID')

param environment = 'dev'
param location = 'germanywestcentral'
param appsLocation = 'francecentral'
param regionCode = 'gwc'
param projectName = 'clis'
param tags = { purpose: 'bootstrap', sizing: 'illustrative' }
param sqlSku = { name: 'Basic', tier: 'Basic', capacity: 5 }
param sqlMaxSizeBytes = 2147483648
param serviceBusSku = 'Basic'
param acrSku = 'Basic'
param logRetentionDays = 30
param logDailyCapGb = 1
param apiResources = { cpu: '0.25', memory: '0.5Gi' }
param workerResources = { cpu: '0.25', memory: '0.5Gi' }
param apiMinReplicas = 0
param apiMaxReplicas = 1
param workerMinReplicas = 1
param workerMaxReplicas = 1
param apiExternalIngress = false
param enableFhir = false
