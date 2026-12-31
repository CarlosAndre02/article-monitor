// The Container Apps environment, its logs and the file share that keeps Ollama's model between starts.

param location string
param environmentName string
param workspaceName string
param appInsightsName string
param storageAccountName string

@description('Name of the environment storage the worker mounts for Ollama.')
param ollamaStorageName string

// Caps what the workspace ingests per day, so a log loop cannot run up the bill. About 4.5 GB a month, within the
// 5 GB Log Analytics gives for free.
var dailyIngestionCapGb = json('0.15')

resource workspace 'Microsoft.OperationalInsights/workspaces@2026-03-01' = {
  name: workspaceName
  location: location
  properties: {
    sku: {
      name: 'PerGB2018'
    }
    retentionInDays: 30
    workspaceCapping: {
      dailyQuotaGb: dailyIngestionCapGb
    }
  }
}

resource appInsights 'Microsoft.Insights/components@2020-02-02' = {
  name: appInsightsName
  location: location
  kind: 'other'
  properties: {
    Application_Type: 'other'
    WorkspaceResourceId: workspace.id
  }
}

resource storage 'Microsoft.Storage/storageAccounts@2026-09-01' = {
  name: storageAccountName
  location: location
  kind: 'StorageV2'
  sku: {
    name: 'Standard_LRS'
  }
  properties: {
    minimumTlsVersion: 'TLS1_2'
    allowBlobPublicAccess: false
    // Container Apps mounts Azure Files over SMB with the account key.
    allowSharedKeyAccess: true
  }
}

resource fileService 'Microsoft.Storage/storageAccounts/fileServices@2026-09-01' = {
  parent: storage
  name: 'default'
}

resource ollamaShare 'Microsoft.Storage/storageAccounts/fileServices/shares@2026-09-01' = {
  parent: fileService
  name: 'ollama'
  properties: {
    shareQuota: 5 // GB; the embeddinggemma model takes under 1
  }
}

resource environment 'Microsoft.App/managedEnvironments@2026-07-01' = {
  name: environmentName
  location: location
  properties: {
    workloadProfiles: [
      {
        name: 'Consumption'
        workloadProfileType: 'Consumption'
      }
    ]
    // Console and system logs: a container that fails to start only shows up here.
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: workspace.properties.customerId
        sharedKey: workspace.listKeys().primarySharedKey
      }
    }
    // The agent injects its endpoint into the apps, which export over OTLP as anywhere else. Application Insights
    // takes no metrics this way, so only the logs are routed (ADR 0017).
    appInsightsConfiguration: {
      connectionString: appInsights.properties.ConnectionString
    }
    openTelemetryConfiguration: {
      logsConfiguration: {
        destinations: [
          'appInsights'
        ]
      }
    }
  }
}

resource ollamaStorage 'Microsoft.App/managedEnvironments/storages@2026-07-01' = {
  parent: environment
  name: ollamaStorageName
  properties: {
    azureFile: {
      accountName: storage.name
      accountKey: storage.listKeys().keys[0].value
      shareName: ollamaShare.name
      accessMode: 'ReadWrite'
    }
  }
}

output id string = environment.id
output ollamaStorageName string = ollamaStorage.name
