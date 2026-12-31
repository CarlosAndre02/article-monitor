// Azure SQL Database under the free offer (ADR 0017). Only Entra ID signs in: the operator is the server's
// administrator, and the processes' identities become database users through database-users.sql.

param location string
param serverName string
param databaseName string

@description('Entra object id of the operator, the server administrator.')
param operatorObjectId string

@description('Sign-in name of the operator (UPN), shown as the administrator login.')
param operatorLogin string

resource server 'Microsoft.Sql/servers@2025-01-01' = {
  name: serverName
  location: location
  properties: {
    minimalTlsVersion: '1.2'
    publicNetworkAccess: 'Enabled'
    administrators: {
      administratorType: 'ActiveDirectory'
      azureADOnlyAuthentication: true
      principalType: 'User'
      login: operatorLogin
      sid: operatorObjectId
      tenantId: tenant().tenantId
    }
  }
}

// The 0.0.0.0 rule is Azure's "allow Azure services": the container apps have no fixed outbound address. Whoever
// reaches the server still needs an Entra identity the database knows.
resource azureServices 'Microsoft.Sql/servers/firewallRules@2025-01-01' = {
  parent: server
  name: 'AllowAllWindowsAzureIps'
  properties: {
    startIpAddress: '0.0.0.0'
    endIpAddress: '0.0.0.0'
  }
}

resource database 'Microsoft.Sql/servers/databases@2025-01-01' = {
  parent: server
  name: databaseName
  location: location
  sku: {
    name: 'GP_S_Gen5_2'
    tier: 'GeneralPurpose'
    family: 'Gen5'
    capacity: 2
  }
  properties: {
    useFreeLimit: true
    // Once the monthly allowance is spent, the database pauses until the next month instead of billing (ADR 0017).
    freeLimitExhaustionBehavior: 'AutoPause'
    minCapacity: json('0.5')
    maxSizeBytes: 34359738368 // 32 GB, the free offer's limit
    requestedBackupStorageRedundancy: 'Local'
    zoneRedundant: false
  }
}

output serverFqdn string = server.properties.fullyQualifiedDomainName
output databaseName string = database.name
