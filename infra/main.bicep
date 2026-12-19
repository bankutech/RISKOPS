// -----------------------------------------------------------------------------
// RiskOps Azure Infrastructure Template (Bicep)
// Target architecture: App Service (.NET 10, System-Assigned Managed Identity)
// + Key Vault (RBAC) + Azure SQL Database + Blob Storage (RBAC, zero account keys)
// + Application Insights + Log Analytics + Static Web App.
// NOTE: Template only — NOT automatically deployed to avoid unauthorized charges.
// -----------------------------------------------------------------------------

@description('Azure region for all resources.')
param location string = resourceGroup().location

@description('Short unique prefix (lowercase letters/numbers).')
@minLength(4)
@maxLength(16)
param namePrefix string

@secure()
@description('Azure SQL Server administrator password (stored in Key Vault, never inline in App Service settings).')
param sqlAdminPassword string

@secure()
@description('JWT signing key (min 32 random characters; stored in Key Vault, never inline in App Service settings).')
param jwtSigningKey string

@description('Static Web App SKU. Standard is required for Linked Backend (/api/* same-origin proxy for SameSite=Strict cookies).')
@allowed([
  'Free'
  'Standard'
])
param staticWebAppSku string = 'Standard'

@description('Enable Key Vault purge protection (recommended for production vaults; prevents permanent deletion during retention window).')
param enableKeyVaultPurgeProtection bool = true

@description('Allow Azure-internal services (0.0.0.0) through Azure SQL firewall. Set false in strict enterprise deployments using Private Endpoints.')
param allowAzureServicesSqlFirewall bool = true

@description('Optional extra HTTPS CORS origin (e.g., custom domain) appended as Cors__AllowedOrigins__1 when non-empty.')
param additionalCorsOrigin string = ''

var appServicePlanName = '${namePrefix}-asp'
var apiAppName = '${namePrefix}-api'
var sqlServerName = '${namePrefix}-sql'
var sqlDbName = 'RiskOpsDb'
var storageName = '${toLower(namePrefix)}stor'
var keyVaultName = '${toLower(namePrefix)}-kv'
var lawName = '${namePrefix}-law'
var appInsightsName = '${namePrefix}-ai'
var swaName = '${namePrefix}-web'

// Built-in Azure RBAC role definition IDs
var keyVaultSecretsUserRoleId = '4633458b-17de-408a-b874-0445c86b69e6'
var storageBlobDataContributorRoleId = 'ba92f5b4-2d11-453d-a403-e96b0029c9fe'

resource logAnalytics 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: lawName
  location: location
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: 30
  }
}

resource appInsights 'Microsoft.Insights/components@2020-02-02' = {
  name: appInsightsName
  location: location
  kind: 'web'
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: logAnalytics.id
  }
}

resource storage 'Microsoft.Storage/storageAccounts@2023-05-01' = {
  name: storageName
  location: location
  sku: { name: 'Standard_LRS' }
  kind: 'StorageV2'
  properties: {
    allowBlobPublicAccess: false
    allowSharedKeyAccess: false
    minimumTlsVersion: 'TLS1_2'
    supportsHttpsTrafficOnly: true
  }
}

resource blobService 'Microsoft.Storage/storageAccounts/blobServices@2023-05-01' = {
  parent: storage
  name: 'default'
  properties: {
    deleteRetentionPolicy: {
      enabled: true
      days: 14
    }
    containerDeleteRetentionPolicy: {
      enabled: true
      days: 14
    }
  }
}

resource blobContainer 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' = {
  parent: blobService
  name: 'riskops-attachments'
  properties: {
    publicAccess: 'None'
  }
}

resource sqlServer 'Microsoft.Sql/servers@2023-08-01-preview' = {
  name: sqlServerName
  location: location
  properties: {
    administratorLogin: 'riskopsadmin'
    administratorLoginPassword: sqlAdminPassword
    minimalTlsVersion: '1.2'
  }
}

resource sqlDb 'Microsoft.Sql/servers/databases@2023-08-01-preview' = {
  parent: sqlServer
  name: sqlDbName
  location: location
  sku: {
    name: 'Basic'
    tier: 'Basic'
  }
}

resource allowAzureServices 'Microsoft.Sql/servers/firewallRules@2023-08-01-preview' = if (allowAzureServicesSqlFirewall) {
  parent: sqlServer
  name: 'AllowAzureServices'
  properties: {
    startIpAddress: '0.0.0.0'
    endIpAddress: '0.0.0.0'
  }
}

resource keyVault 'Microsoft.KeyVault/vaults@2023-07-01' = {
  name: keyVaultName
  location: location
  properties: {
    tenantId: subscription().tenantId
    enableRbacAuthorization: true
    enableSoftDelete: true
    enablePurgeProtection: enableKeyVaultPurgeProtection
    softDeleteRetentionInDays: 90
    sku: {
      family: 'A'
      name: 'standard'
    }
  }
}

resource sqlConnSecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: keyVault
  name: 'sql-connection-string'
  properties: {
    value: 'Server=tcp:${sqlServer.properties.fullyQualifiedDomainName},1433;Initial Catalog=${sqlDbName};Persist Security Info=False;User ID=riskopsadmin;Password=${sqlAdminPassword};MultipleActiveResultSets=False;Encrypt=True;TrustServerCertificate=False;Connection Timeout=30;'
  }
}

resource jwtSecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: keyVault
  name: 'jwt-signing-key'
  properties: {
    value: jwtSigningKey
  }
}

resource appServicePlan 'Microsoft.Web/serverfarms@2023-12-01' = {
  name: appServicePlanName
  location: location
  kind: 'linux'
  sku: {
    name: 'B1'
    tier: 'Basic'
  }
  properties: {
    reserved: true
  }
}

resource staticWebApp 'Microsoft.Web/staticSites@2023-12-01' = {
  name: swaName
  location: location
  sku: {
    name: staticWebAppSku
    tier: staticWebAppSku
  }
  properties: {}
}

resource apiApp 'Microsoft.Web/sites@2023-12-01' = {
  name: apiAppName
  location: location
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    serverFarmId: appServicePlan.id
    httpsOnly: true
    clientAffinityEnabled: false
    siteConfig: {
      linuxFxVersion: 'DOTNETCORE|10.0'
      alwaysOn: true
      http20Enabled: true
      use32BitWorkerProcess: false
      ftpsState: 'Disabled'
      minTlsVersion: '1.2'
      healthCheckPath: '/health/ready'
      appSettings: concat([
        { name: 'ASPNETCORE_ENVIRONMENT', value: 'Production' }
        { name: 'ReverseProxy__Enabled', value: 'true' }
        { name: 'OpenApi__Enabled', value: 'false' }
        { name: 'ConnectionStrings__DefaultConnection', value: '@Microsoft.KeyVault(SecretUri=${sqlConnSecret.properties.secretUri})' }
        { name: 'Jwt__SigningKey', value: '@Microsoft.KeyVault(SecretUri=${jwtSecret.properties.secretUri})' }
        { name: 'Storage__Provider', value: 'AzureBlob' }
        { name: 'Storage__AzureBlobServiceUri', value: storage.properties.primaryEndpoints.blob }
        { name: 'Storage__AzureBlobContainerName', value: 'riskops-attachments' }
        { name: 'APPLICATIONINSIGHTS_CONNECTION_STRING', value: appInsights.properties.ConnectionString }
        { name: 'Cors__AllowedOrigins__0', value: 'https://${staticWebApp.properties.defaultHostname}' }
        { name: 'Database__AutoMigrateOnStartup', value: 'false' }
        { name: 'Seed__Enabled', value: 'false' }
      ], empty(additionalCorsOrigin) ? [] : [
        { name: 'Cors__AllowedOrigins__1', value: additionalCorsOrigin }
      ])
    }
  }
}

resource kvSecretsUserRole 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(keyVault.id, apiApp.id, keyVaultSecretsUserRoleId)
  scope: keyVault
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', keyVaultSecretsUserRoleId)
    principalId: apiApp.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

resource blobContributorRole 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(storage.id, apiApp.id, storageBlobDataContributorRoleId)
  scope: storage
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', storageBlobDataContributorRoleId)
    principalId: apiApp.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

resource apiAppDiagnostics 'Microsoft.Insights/diagnosticSettings@2021-05-01-preview' = {
  name: '${apiAppName}-diag'
  scope: apiApp
  properties: {
    workspaceId: logAnalytics.id
    logs: [
      { category: 'AppServiceHTTPLogs', enabled: true }
      { category: 'AppServiceConsoleLogs', enabled: true }
      { category: 'AppServiceAppLogs', enabled: true }
    ]
  }
}

resource swaLinkedBackend 'Microsoft.Web/staticSites/linkedBackends@2023-12-01' = if (staticWebAppSku == 'Standard') {
  parent: staticWebApp
  name: 'riskops-api-backend'
  properties: {
    backendResourceId: apiApp.id
    region: location
  }
}

output apiHostname string = apiApp.properties.defaultHostName
output webHostname string = staticWebApp.properties.defaultHostname
output sqlServerFqdn string = sqlServer.properties.fullyQualifiedDomainName
output keyVaultName string = keyVault.name
output storageBlobUri string = storage.properties.primaryEndpoints.blob
