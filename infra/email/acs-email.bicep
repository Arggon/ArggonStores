// #1005 — Azure Communication Services Email for transactional mail (prod only).
// IaC-only: no pipeline deploys this. Do NOT apply until Gonzalo OKs (see
// docs/runbooks/acs-email-setup.md). `enableAcsEmail` defaults to false, so a
// deploy with default params creates nothing.
//
// Auth model: the API Container App's managed identity calls the ACS endpoint via
// DefaultAzureCredential (AZURE_CLIENT_ID for a user-assigned identity). No
// connection string or access key is emitted or stored anywhere.
//
// WARNING: Microsoft lists ACS Email as RETIRING on 2028-09-30 and recommends not
// onboarding new solutions (learn.microsoft.com/azure/communication-services/
// acs-retirement-and-breaking-changes-guide). Keep callers on IEmailSender so the
// provider can be swapped.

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

param tags object = {}

resource emailService 'Microsoft.Communication/emailServices@2023-04-01' = if (enableAcsEmail) {
  name: '${namePrefix}-email'
  location: 'global'
  tags: tags
  properties: {
    dataLocation: dataLocation
  }
}

// Customer-managed custom domain only (no Azure-managed *.azurecomm.net domain).
resource domain 'Microsoft.Communication/emailServices/domains@2023-04-01' = if (enableAcsEmail) {
  parent: emailService
  name: customDomainName
  location: 'global'
  tags: tags
  properties: {
    domainManagement: 'CustomerManaged'
    userEngagementTracking: 'Disabled'
  }
}

resource sender 'Microsoft.Communication/emailServices/domains/senderUsernames@2023-04-01' = if (enableAcsEmail) {
  parent: domain
  name: senderUsername
  properties: {
    username: senderUsername
    displayName: senderDisplayName
  }
}

resource communicationService 'Microsoft.Communication/communicationServices@2023-04-01' = if (enableAcsEmail) {
  name: '${namePrefix}-acs'
  location: 'global'
  tags: tags
  properties: {
    dataLocation: dataLocation
    // Linking fails until the domain is Verified; first apply with an unverified
    // domain may need a second apply after DNS verification (see runbook step 4).
    linkedDomains: [
      domain.id
    ]
  }
}

// Least privilege: no built-in role is narrower than Contributor for ACS email
// send with Entra auth. Microsoft documents a custom role with exactly these two
// actions (managed-identity email sample). Scoped to this ACS resource only.
var sendRoleName = guid(resourceGroup().id, 'acs-email-sender')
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

// Non-secret app config (set on the API Container App only after the Engineer's
// AcsEmailSender PR has merged):
//   Email__Provider=Acs, Email__Acs__Endpoint, Email__FromAddress, AZURE_CLIENT_ID
output acsEndpoint string = enableAcsEmail ? 'https://${communicationService!.properties.hostName}' : ''
output fromAddress string = enableAcsEmail ? '${senderUsername}@${customDomainName}' : ''
output domainVerificationRecords object = enableAcsEmail ? domain!.properties.verificationRecords : {}
