// The Azure environment of ADR 0017, applied as a deployment stack on its own resource group (ADR 0018). The steps
// that create it from nothing, and those that switch it on and off, are in docs/azure.md.

@description('Region of every resource; the resource group\'s by default.')
param location string = resourceGroup().location

@description('Entra object id of the operator: SQL administrator and writer of the Key Vault secrets.')
param operatorObjectId string

@description('Sign-in name (UPN) of the operator, shown as the SQL administrator login.')
param operatorLogin string

@description('Registry and owner the images are pulled from, e.g. ghcr.io/<owner>.')
param imageRepositoryPrefix string

@description('Tag of the images of this deploy: the commit the pipeline built.')
param imageTag string

@description('Ollama image of the worker\'s sidecar: the version that runs locally.')
param ollamaImage string = 'docker.io/ollama/ollama:0.40.21'

@description('Id of the Discord server the bot registers its commands in.')
param discordGuildId string

@description('False on the first deploy: the apps need the Key Vault secrets, which only exist after it.')
param deployApps bool = true

// Globally unique names take a suffix stable for the resource group.
var suffix = uniqueString(resourceGroup().id)

var appNames = {
  api: 'article-monitor-api'
  bot: 'article-monitor-bot'
  worker: 'article-monitor-worker'
}

var databaseName = 'article-monitor'
var ollamaStorageName = 'ollama'

// database-users.sql creates the database users by these names.
resource apiIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2024-11-30' = {
  name: 'id-article-monitor-api'
  location: location
}

resource botIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2024-11-30' = {
  name: 'id-article-monitor-bot'
  location: location
}

resource workerIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2024-11-30' = {
  name: 'id-article-monitor-worker'
  location: location
}

resource migrateIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2024-11-30' = {
  name: 'id-article-monitor-migrate'
  location: location
}

module keyVault 'modules/key-vault.bicep' = {
  name: 'key-vault'
  params: {
    location: location
    name: 'kv-am-${suffix}'
    readers: [
      { id: apiIdentity.id, principalId: apiIdentity.properties.principalId }
      { id: botIdentity.id, principalId: botIdentity.properties.principalId }
      { id: workerIdentity.id, principalId: workerIdentity.properties.principalId }
    ]
    operatorObjectId: operatorObjectId
  }
}

module database 'modules/database.bicep' = {
  name: 'database'
  params: {
    location: location
    serverName: 'sql-article-monitor-${suffix}'
    databaseName: databaseName
    operatorObjectId: operatorObjectId
    operatorLogin: operatorLogin
  }
}

module environment 'modules/environment.bicep' = {
  name: 'environment'
  params: {
    location: location
    environmentName: 'cae-article-monitor'
    workspaceName: 'log-article-monitor'
    appInsightsName: 'appi-article-monitor'
    storageAccountName: 'stam${suffix}'
    ollamaStorageName: ollamaStorageName
  }
}

module migrationJob 'modules/migration-job.bicep' = {
  name: 'migration-job'
  params: {
    location: location
    name: 'article-monitor-migrate'
    environmentId: environment.outputs.id
    image: '${imageRepositoryPrefix}/article-monitor-migrate:${imageTag}'
    migrateIdentity: {
      id: migrateIdentity.id
      clientId: migrateIdentity.properties.clientId
    }
    sqlServerFqdn: database.outputs.serverFqdn
    databaseName: database.outputs.databaseName
  }
}

module apps 'modules/apps.bicep' = if (deployApps) {
  name: 'apps'
  params: {
    location: location
    environmentId: environment.outputs.id
    keyVaultUri: keyVault.outputs.uri
    sqlServerFqdn: database.outputs.serverFqdn
    databaseName: database.outputs.databaseName
    names: appNames
    images: {
      api: '${imageRepositoryPrefix}/${appNames.api}:${imageTag}'
      bot: '${imageRepositoryPrefix}/${appNames.bot}:${imageTag}'
      worker: '${imageRepositoryPrefix}/${appNames.worker}:${imageTag}'
    }
    identities: {
      api: { id: apiIdentity.id, clientId: apiIdentity.properties.clientId }
      bot: { id: botIdentity.id, clientId: botIdentity.properties.clientId }
      worker: { id: workerIdentity.id, clientId: workerIdentity.properties.clientId }
    }
    ollamaImage: ollamaImage
    ollamaStorageName: environment.outputs.ollamaStorageName
    discordGuildId: discordGuildId
  }
}

output keyVaultName string = keyVault.outputs.name
output sqlServerFqdn string = database.outputs.serverFqdn
output databaseName string = database.outputs.databaseName
