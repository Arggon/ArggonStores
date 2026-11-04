// #1005 — Azure Communication Services Email for transactional mail (prod only).
// IaC-only: no pipeline deploys this. Do NOT apply until Gonzalo OKs (see
// docs/runbooks/acs-email-setup.md). `enableAcsEmail` defaults to false, so a
// deploy with default params creates nothing.
//
// Auth model: the API Container App's managed identity calls the ACS endpoint via
// DefaultAzureCredential (AZURE_CLIENT_ID for a user-assigned identity). No
// connection string or access key is emitted or stored anywhere.
//
// WARNING: ACS Email RETIRES after 2028-09-30 (learn.microsoft.com/azure/
// communication-services/acs-retirement-and-breaking-changes-guide). Gonzalo chose
// ACS on 2026-11-04; migration to another provider is tracked in #1178 and must land
// before 2028-09-30. Keep callers on IEmailSender so the swap is config + adapter.

@description('Master switch. false (default) = deploy creates no resources.')
param enableAcsEmail bool = false

@description('Base name, e.g. arggonstores-prod. Resources get -email / -acs suffixes.')
param namePrefix string

@description('Custom sending domain, e.g. mail.arggonstores.com. Requires DNS records (runbook).')
param customDomainName string

@description('ACS data location (data at rest). Brazil South region maps to "Brazil".')
@allowed([
  'Brazil'
  'UnitedStates'
  'Europe'
])
param dataLocation string = 'Brazil'

@description('Principal (object) id of the API Container App managed identity. Empty = skip role assignment.')
param apiPrincipalId string = ''

@description('Sender local part on the custom domain (Email__FromAddress = <this>@<customDomainName>).')
param senderUsername string = 'noreply'

@description('Display name for the sender username.')
param senderDisplayName string = 'ArggonStores'

@description('Link the domain to the Communication Service. Keep false on the first apply; set true only after Domain/SPF/DKIM/DKIM2 show Verified (runbook step 3). Once linked, keep true on EVERY re-apply: false unlinks the domain and breaks sending.')
param linkDomain bool = false

@description('Send ACS Email logs (send, delivery status, engagement) to Log Analytics. Requires logAnalyticsWorkspaceId.')
param enableDiagnostics bool = false

@description('Existing Log Analytics workspace resource id (same one App Insights uses). Logs hold recipient emails (PII): confirm the workspace is in Brazil South (or another approved region) BEFORE enableDiagnostics=true.')
param logAnalyticsWorkspaceId string = ''

@description('Enable send-failure / suppression-spike alerts. Requires enableDiagnostics and actionGroupId. Apply only after Gonzalo OK.')
param enableAlerts bool = false

@description('Action group resource id for alert notifications (same convention as infra/monitoring).')
param actionGroupId string = ''

@description('Alert when failed (Failed/Bounced) deliveries in 1h exceed this count.')
param failedDeliveryThreshold int = 5

@description('Alert when suppressed deliveries in 1h exceed this count.')
param suppressedDeliveryThreshold int = 10

param tags object = {}

resource emailService 'Microsoft.Communication/emailServices@2025-05-01' = if (enableAcsEmail) {
  name: '${namePrefix}-email'
  location: 'global'
  tags: tags
  properties: {
    dataLocation: dataLocation
  }
}

// Customer-managed custom domain only (no Azure-managed *.azurecomm.net domain).
resource domain 'Microsoft.Communication/emailServices/domains@2025-05-01' = if (enableAcsEmail) {
  parent: emailService
  name: customDomainName
  location: 'global'
  tags: tags
  properties: {
    domainManagement: 'CustomerManaged'
    userEngagementTracking: 'Disabled'
  }
}

resource sender 'Microsoft.Communication/emailServices/domains/senderUsernames@2025-05-01' = if (enableAcsEmail) {
  parent: domain
  name: senderUsername
  properties: {
    username: senderUsername
    displayName: senderDisplayName
  }
}

resource communicationService 'Microsoft.Communication/communicationServices@2025-05-01' = if (enableAcsEmail) {
  name: '${namePrefix}-acs'
  location: 'global'
  tags: tags
  properties: {
    dataLocation: dataLocation
    // Security: no access-key auth; the API uses Entra (managed identity) only.
    disableLocalAuth: true
    // Linking fails until the domain is Verified: two-phase apply via linkDomain
    // (false first, true after runbook step 3). No hand-editing.
    linkedDomains: linkDomain ? [
      domain.id
    ] : []
  }
}

// Least privilege: no built-in role is narrower than Contributor for ACS email
// send with Entra auth. Microsoft documents a custom role with exactly these two
// actions (managed-identity email sample). The assignment is scoped to this ACS
// resource only.
// NOTE (Security): CommunicationServices/Write is control-plane — it also lets the
// identity modify the ACS resource itself (e.g. linkedDomains). ACS has no send-only
// dataAction today; revisit and drop Write if Microsoft ships one.
// assignableScopes is the resource group, not the ACS resource: the role definition
// is created in the same deployment as the resource, and a definition scoped to a
// not-yet-existing resource id is not supported reliably. Consequence: anyone with
// User Access Administrator on the RG could assign this role to other principals
// in the RG; the name/description make its purpose explicit.
// namePrefix in the seed so a second deployment (e.g. staging) in the same RG
// does not collide with/overwrite this definition.
var sendRoleName = guid(resourceGroup().id, namePrefix, 'acs-email-sender')
resource emailSenderRole 'Microsoft.Authorization/roleDefinitions@2022-04-01' = if (enableAcsEmail) {
  name: sendRoleName
  properties: {
    roleName: 'ArggonStores ACS Email Sender (${namePrefix})'
    description: '#1005: minimum actions to send email via ACS with Entra ID auth.'
    type: 'CustomRole'
    permissions: [
      {
        actions: [
          'Microsoft.Communication/CommunicationServices/Read'
          'Microsoft.Communication/CommunicationServices/Write'
        ]
        notActions: []
      }
    ]
    assignableScopes: [
      resourceGroup().id
    ]
  }
}

// Assigned directly to the identity (ACS ignores group-based assignments for MIs).
resource apiSendAssignment 'Microsoft.Authorization/roleAssignments@2022-04-01' = if (enableAcsEmail && !empty(apiPrincipalId)) {
  name: guid(communicationService.id, apiPrincipalId, sendRoleName)
  scope: communicationService
  properties: {
    roleDefinitionId: emailSenderRole.id
    principalId: apiPrincipalId
    principalType: 'ServicePrincipal'
  }
}

// Alert queries use a rolling count over the rule's 1h window (no bin()), so a
// spike straddling two hourly bins is not missed (Reviewer low, round 2).
// --- Observability (H4) ------------------------------------------------------
// Categories per ACS Email logs docs: EmailSendMailOperational (API requests),
// EmailStatusUpdateOperational (delivery status incl. Failed/Suppressed),
// EmailUserEngagementOperational (empty while engagement tracking is Disabled).
resource emailDiagnostics 'Microsoft.Insights/diagnosticSettings@2021-05-01-preview' = if (enableAcsEmail && enableDiagnostics && !empty(logAnalyticsWorkspaceId)) {
  name: 'acs-email-to-law'
  scope: communicationService
  properties: {
    workspaceId: logAnalyticsWorkspaceId
    logAnalyticsDestinationType: 'Dedicated'
    logs: [
      {
        category: 'EmailSendMailOperational'
        enabled: true
      }
      {
        category: 'EmailStatusUpdateOperational'
        enabled: true
      }
      {
        category: 'EmailUserEngagementOperational'
        enabled: true
      }
    ]
  }
}

var alertsOn = enableAcsEmail && enableDiagnostics && enableAlerts && !empty(logAnalyticsWorkspaceId) && !empty(actionGroupId)

var failedQuery = format('''
ACSEmailStatusUpdateOperational
| where DeliveryStatus in ("Failed", "Bounced")
| summarize Failed=count()
| where Failed > {0}
''', failedDeliveryThreshold)

var suppressedQuery = format('''
ACSEmailStatusUpdateOperational
| where DeliveryStatus == "Suppressed"
| summarize Suppressed=count()
| where Suppressed > {0}
''', suppressedDeliveryThreshold)

resource failedAlert 'Microsoft.Insights/scheduledQueryRules@2023-03-15-preview' = if (alertsOn) {
  name: '${namePrefix}-acs-email-failed'
  location: resourceGroup().location
  tags: tags
  properties: {
    displayName: 'ACS Email delivery failures (#1005)'
    description: 'Failed/Bounced deliveries > ${failedDeliveryThreshold} in 1h. No PII in the query output.'
    severity: 2
    enabled: true
    autoMitigate: true
    evaluationFrequency: 'PT15M'
    windowSize: 'PT1H'
    scopes: [ logAnalyticsWorkspaceId ]
    criteria: {
      allOf: [
        {
          query: failedQuery
          timeAggregation: 'Count'
          operator: 'GreaterThan'
          threshold: 0
          failingPeriods: {
            numberOfEvaluationPeriods: 1
            minFailingPeriodsToAlert: 1
          }
        }
      ]
    }
    actions: {
      actionGroups: [ actionGroupId ]
    }
  }
}

resource suppressedAlert 'Microsoft.Insights/scheduledQueryRules@2023-03-15-preview' = if (alertsOn) {
  name: '${namePrefix}-acs-email-suppressed'
  location: resourceGroup().location
  tags: tags
  properties: {
    displayName: 'ACS Email suppression spike (#1005)'
    description: 'Suppressed deliveries > ${suppressedDeliveryThreshold} in 1h (suppression list / reputation).'
    severity: 3
    enabled: true
    autoMitigate: true
    evaluationFrequency: 'PT15M'
    windowSize: 'PT1H'
    scopes: [ logAnalyticsWorkspaceId ]
    criteria: {
      allOf: [
        {
          query: suppressedQuery
          timeAggregation: 'Count'
          operator: 'GreaterThan'
          threshold: 0
          failingPeriods: {
            numberOfEvaluationPeriods: 1
            minFailingPeriodsToAlert: 1
          }
        }
      ]
    }
    actions: {
      actionGroups: [ actionGroupId ]
    }
  }
}

// Non-secret app config (set on the API Container App only after the Engineer's
// AcsEmailSender PR #1180 has merged):
//   Email__Provider=Acs, Email__Acs__Endpoint, Email__FromAddress, AZURE_CLIENT_ID
output acsEndpoint string = enableAcsEmail ? 'https://${communicationService!.properties.hostName}' : ''
output fromAddress string = enableAcsEmail ? '${senderUsername}@${customDomainName}' : ''
output domainVerificationRecords object = enableAcsEmail ? domain!.properties.verificationRecords : {}
