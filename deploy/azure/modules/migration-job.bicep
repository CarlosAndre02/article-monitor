// The migrations, as a job inside the environment (ADR 0019): the database only lets Azure services in, and only
// this identity may change the schema. It needs no Key Vault secret, so it exists before the apps do.

import { commonEnv, sqlConnectionString, containerResources, identity } from 'shared.bicep'

param location string
param name string
param environmentId string
param image string
param migrateIdentity identity
param sqlServerFqdn string
param databaseName string

resource migrate 'Microsoft.App/jobs@2026-07-01' = {
  name: name
  location: location
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: { '${migrateIdentity.id}': {} }
  }
  properties: {
    environmentId: environmentId
    workloadProfileName: 'Consumption'
    configuration: {
      triggerType: 'Manual'
      replicaTimeout: 600
      replicaRetryLimit: 0
      manualTriggerConfig: {
        parallelism: 1
        replicaCompletionCount: 1
      }
    }
    template: {
      containers: [
        {
          name: 'migrate'
          image: image
          resources: containerResources('0.25', '0.5Gi')
          // The bundle builds the context through the worker's configuration: the connection string is all it needs.
          env: concat(commonEnv, [
            {
              name: 'ConnectionStrings__ArticleMonitor'
              value: sqlConnectionString(sqlServerFqdn, databaseName, migrateIdentity.clientId)
            }
          ])
        }
      ]
    }
  }
}
