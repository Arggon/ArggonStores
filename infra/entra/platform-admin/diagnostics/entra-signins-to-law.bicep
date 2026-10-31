// #1093 S2 — Entra ID diagnostic settings → Log Analytics (M11 dependency).
// DO NOT deploy from this PR. S2-apply + Entra ID P2 diagnostics NEED GONZALO'S OK.
//
// M11: SignInLogs + AuditLogs. PIM activation/eligibility events appear in
// AuditLogs — Entra has no separate "PIM" diagnostic category (Architect H1).
// S2-apply MUST set the target LAW retention to >= 365 days (Architect H3 /
// Security P3). Raising retention has a cost impact — needs Gonzalo's OK.
// Category names: confirm against the live tenant catalog at apply time.

@description('Log Analytics workspace resource id that receives Entra logs.')
param logAnalyticsWorkspaceId string

@description('Diagnostic setting name (tenant-scoped under Microsoft.AAD).')
param diagnosticSettingName string = 'arggonstores-platformadmin-entra'

@description('Enable SignInLogs export (needed for break-glass sign-in alerts).')
param enableSignInLogs bool = true

@description('Enable AuditLogs export.')
param enableAuditLogs bool = true

@description('Enable NonInteractiveUserSignInLogs export.')
param enableNonInteractiveSignInLogs bool = true

@description('Enable ServicePrincipalSignInLogs export.')
param enableServicePrincipalSignInLogs bool = false

resource entraDiagnostics 'Microsoft.AAD/diagnosticSettings@2017-04-01' = {
  name: diagnosticSettingName
  properties: {
    workspaceId: logAnalyticsWorkspaceId
    logs: [
      {
        category: 'SignInLogs'
        enabled: enableSignInLogs
        retentionPolicy: {
          enabled: false
          days: 0
        }
      }
      {
        category: 'AuditLogs'
        enabled: enableAuditLogs
        retentionPolicy: {
          enabled: false
          days: 0
        }
      }
      {
        category: 'NonInteractiveUserSignInLogs'
        enabled: enableNonInteractiveSignInLogs
        retentionPolicy: {
          enabled: false
          days: 0
        }
      }
      {
        category: 'ServicePrincipalSignInLogs'
        enabled: enableServicePrincipalSignInLogs
        retentionPolicy: {
          enabled: false
          days: 0
        }
      }
    ]
  }
}

output diagnosticSettingNameOut string = entraDiagnostics.name
output workspaceIdOut string = logAnalyticsWorkspaceId
