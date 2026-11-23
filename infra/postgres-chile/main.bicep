targetScope = 'resourceGroup'






@description('Azure region of the server. ADR-0013: production database region is Chile Central.')
param location string = 'chilecentral'

@minLength(3)
@maxLength(63)
@description('Globally unique server name in lowercase letters, digits and hyphens.')
param serverName string

@description('Microsoft Entra tenant id used for the server authentication config.')
param tenantId string

@minValue(7)
@maxValue(35)
@description('Backup retention in days (7 is the Flexible Server minimum).')
param backupRetentionDays int = 7

@minValue(32)
@maxValue(16384)
@description('Storage size in GiB (32 is the Flexible Server minimum).')
param storageSizeGB int = 32

@description('Burstable SKU; Standard_B1ms is the smallest production fit today.')
param skuName string = 'Standard_B1ms'

param tags object = {}

resource server 'Microsoft.DBforPostgreSQL/flexibleServers@2024-08-01' = {
  name: serverName
  location: location
  sku: {
    name: skuName
    tier: 'Burstable'
  }
  properties: {
    version: '16'
    storage: {
      storageSizeGB: storageSizeGB
      autoGrow: 'Disabled'
    }
    backup: {
      backupRetentionDays: backupRetentionDays
      geoRedundantBackup: 'Disabled'
    }
    highAvailability: {
      mode: 'Disabled'
    }
    authConfig: {
      activeDirectoryAuth: 'Enabled'
      passwordAuth: 'Disabled'
      tenantId: tenantId
    }
    network: {
      publicNetworkAccess: 'Enabled'
    }
  }
  tags: union(tags, {
    'aspire-resource-name': 'postgres'
    'managed-by': 'infra/postgres-chile (ADR-0013)'
  })
}

resource database 'Microsoft.DBforPostgreSQL/flexibleServers/databases@2024-08-01' = {
  parent: server
  name: 'stores'
  properties: {
    charset: 'UTF8'
    collation: 'en_US.utf8'
  }
}



resource firewallAllowAzure 'Microsoft.DBforPostgreSQL/flexibleServers/firewallRules@2024-08-01' = {
  parent: server
  name: 'AllowAllAzureIps'
  properties: {
    startIpAddress: '0.0.0.0'
    endIpAddress: '0.0.0.0'
  }
}

output serverName string = server.name
output fqdn string = server.properties.fullyQualifiedDomainName
