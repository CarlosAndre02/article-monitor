// The three processes as container apps (ADR 0017). Their secrets come from Key Vault: every secret named here must
// exist in the vault before this module is deployed, or the revision fails to start.

import { commonEnv, sqlConnectionString, containerResources, identity } from 'shared.bicep'

param location string
param environmentId string
param keyVaultUri string
param sqlServerFqdn string
param databaseName string

@description('Names of the apps, by process.')
param names { api: string, bot: string, worker: string }

@description('Images of the apps, by process.')
param images { api: string, bot: string, worker: string }

@description('Identities of the apps, by process.')
param identities { api: identity, bot: identity, worker: identity }

param ollamaImage string
param ollamaStorageName string

@description('Id of the Discord server the bot registers its commands in.')
param discordGuildId string

// Worker and bot never run twice: the same Discord token answers twice, and the worker does not share its sources
// between instances (ADR 0002). The deploy stops the old revision before starting the new one (ADR 0019).
var singleReplica = {
  minReplicas: 1
  maxReplicas: 1
}

func vaultSecret(vaultUri string, name string, identityId string) object => {
  name: name
  keyVaultUrl: '${vaultUri}secrets/${name}'
  identity: identityId
}

resource api 'Microsoft.App/containerApps@2026-07-01' = {
  name: names.api
  location: location
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: { '${identities.api.id}': {} }
  }
  properties: {
    environmentId: environmentId
    workloadProfileName: 'Consumption'
    configuration: {
      activeRevisionsMode: 'Single'
      // Internal: only the bot, inside the environment, reaches the API.
      ingress: {
        external: false
        targetPort: 8080
        transport: 'http'
      }
      secrets: [
        vaultSecret(keyVaultUri, 'api-key', identities.api.id)
      ]
    }
    template: {
      containers: [
        {
          name: 'api'
          image: images.api
          resources: containerResources('0.25', '0.5Gi')
          env: concat(commonEnv, [
            {
              name: 'ConnectionStrings__ArticleMonitor'
              value: sqlConnectionString(sqlServerFqdn, databaseName, identities.api.clientId)
            }
            { name: 'Api__Key', secretRef: 'api-key' }
          ])
        }
      ]
      scale: singleReplica
    }
  }
}

resource bot 'Microsoft.App/containerApps@2026-07-01' = {
  name: names.bot
  location: location
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: { '${identities.bot.id}': {} }
  }
  properties: {
    environmentId: environmentId
    workloadProfileName: 'Consumption'
    configuration: {
      activeRevisionsMode: 'Single'
      secrets: [
        vaultSecret(keyVaultUri, 'discord-token', identities.bot.id)
        vaultSecret(keyVaultUri, 'api-key', identities.bot.id)
      ]
    }
    template: {
      containers: [
        {
          name: 'bot'
          image: images.bot
          resources: containerResources('0.25', '0.5Gi')
          env: concat(commonEnv, [
            { name: 'ArticleMonitorApi__BaseUrl', value: 'https://${api.properties.configuration.ingress.fqdn}' }
            { name: 'ArticleMonitorApi__Key', secretRef: 'api-key' }
            { name: 'Discord__Token', secretRef: 'discord-token' }
            { name: 'Discord__GuildId', value: discordGuildId }
          ])
        }
      ]
      scale: singleReplica
    }
  }
}

resource worker 'Microsoft.App/containerApps@2026-07-01' = {
  name: names.worker
  location: location
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: { '${identities.worker.id}': {} }
  }
  properties: {
    environmentId: environmentId
    workloadProfileName: 'Consumption'
    configuration: {
      activeRevisionsMode: 'Single'
      secrets: [
        vaultSecret(keyVaultUri, 'anthropic-api-key', identities.worker.id)
        vaultSecret(keyVaultUri, 'alerts-webhook-url', identities.worker.id)
      ]
    }
    template: {
      containers: [
        {
          name: 'worker'
          image: images.worker
          resources: containerResources('0.5', '1Gi')
          env: concat(commonEnv, [
            {
              name: 'ConnectionStrings__ArticleMonitor'
              value: sqlConnectionString(sqlServerFqdn, databaseName, identities.worker.clientId)
            }
            { name: 'ANTHROPIC_API_KEY', secretRef: 'anthropic-api-key' }
            { name: 'Alerts__DiscordWebhookUrl', secretRef: 'alerts-webhook-url' }
          ])
        }
        // Sidecar: same replica and network, so the worker keeps reaching it at localhost:11434. The model lives on
        // the file share, and the pull only downloads it on the first start. A failed pull leaves Ollama serving,
        // and the embedding waits for the model as it waits for Ollama itself.
        {
          name: 'ollama'
          image: ollamaImage
          resources: containerResources('0.5', '1Gi')
          command: [ '/bin/sh', '-c' ]
          args: [ 'ollama serve & until ollama list > /dev/null 2>&1; do sleep 1; done; ollama pull embeddinggemma; wait' ]
          volumeMounts: [
            { volumeName: 'ollama', mountPath: '/root/.ollama' }
          ]
        }
      ]
      volumes: [
        { name: 'ollama', storageType: 'AzureFile', storageName: ollamaStorageName }
      ]
      scale: singleReplica
    }
  }
}
