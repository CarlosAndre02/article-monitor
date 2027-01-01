// The secrets' values never pass through here (ADR 0018): the operator writes them once into the vault, and the
// container apps read them with their own identities.

param location string
param name string

@description('Identities that read the secrets: those of the processes.')
param readers { id: string, principalId: string }[]

@description('Entra object id of the operator, who writes the secrets.')
param operatorObjectId string

// Built-in roles: https://learn.microsoft.com/azure/role-based-access-control/built-in-roles
var secretsUserRoleId = '4633458b-17de-408a-b874-0445c86b69e6'
var secretsOfficerRoleId = 'b86a8fe4-44ce-4948-aee5-eccb2c155cd7'

resource vault 'Microsoft.KeyVault/vaults@2026-05-15' = {
  name: name
  location: location
  properties: {
    tenantId: tenant().tenantId
    sku: {
      family: 'A'
      name: 'standard'
    }
    enableRbacAuthorization: true
    // The shortest retention, and no purge protection: a destroyed environment frees the name within a week, or at
    // once by purging it.
    softDeleteRetentionInDays: 7
    enablePurgeProtection: null
  }
}

// Named by the identity's resource id, known before the deploy: the principal id only exists once the identity
// does, and a name built from it leaves these assignments out of every what-if.
resource readerAssignments 'Microsoft.Authorization/roleAssignments@2022-04-01' = [
  for reader in readers: {
    name: guid(vault.id, reader.id, secretsUserRoleId)
    scope: vault
    properties: {
      roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', secretsUserRoleId)
      principalId: reader.principalId
      principalType: 'ServicePrincipal'
    }
  }
]

resource operator 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(vault.id, operatorObjectId, secretsOfficerRoleId)
  scope: vault
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', secretsOfficerRoleId)
    principalId: operatorObjectId
    principalType: 'User'
  }
}

output name string = vault.name
output uri string = vault.properties.vaultUri
