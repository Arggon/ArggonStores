// #1093 S2 — Single-tenant PlatformAdmin app registration + service principal.
// DO NOT deploy from this PR. S2-apply waits for Gonzalo's OK.
//
// F13 (binding): PlatformAdmin issues NO long-lived refresh token.
// Prefer access-token-only (≤ 15 min, F6). This template:
//   - sets isFallbackPublicClient = false
//   - leaves requiredResourceAccess empty (no offline_access)
//   - disables implicit id/access token issuance
//   - tags the app F13-no-refresh-token for S2-apply verification
// Token lifetime / CAE / auth-context ACR are applied via graph-payloads + runbook
// (not available as Microsoft.Graph Bicep types yet).
extension microsoftGraphV1

@description('Display name for the PlatformAdmin API / client app.')
param appDisplayName string = 'ArggonStores PlatformAdmin'

@description('Stable uniqueName for the application (idempotent key).')
param appUniqueName string = 'arggonstores-platform-admin-app'

@description('App ID URI — dedicated admin audience, separate from staff/storefront (F12).')
param identifierUri string = 'api://arggonstores-platform-admin'

@description('Web redirect URIs for the confidential admin client (HTTPS or localhost only).')
param webRedirectUris array = [
  'https://localhost:7201/signin-oidc'
]

@description('Stable GUID for the PlatformAdmin app role. Do not rotate casually.')
param platformAdminAppRoleId string = 'a1000001-1093-4000-8000-000000000001'

@description('Stable GUID for the PlatformAdmin.Access delegated scope.')
param platformAdminScopeId string = 'a1000001-1093-4000-8000-000000000002'

resource adminApp 'Microsoft.Graph/applications@v1.0' = {
  uniqueName: appUniqueName
  displayName: appDisplayName
  description: 'Dedicated single-tenant PlatformAdmin audience (#1093 S2 / ADR-0010 F1 F12). F13: no admin refresh token — access-token-only (≤ 15 min).'
  signInAudience: 'AzureADMyOrg' // F12: single-tenant only — never AzureADMultipleOrgs / personal
  isFallbackPublicClient: false
  identifierUris: [
    identifierUri
  ]
  web: {
    redirectUris: webRedirectUris
    implicitGrantSettings: {
      enableIdTokenIssuance: false
      enableAccessTokenIssuance: false
    }
  }
  api: {
    requestedAccessTokenVersion: 2
    oauth2PermissionScopes: [
      {
        id: platformAdminScopeId
        adminConsentDisplayName: 'Access PlatformAdmin API'
        adminConsentDescription: 'Allows the signed-in PlatformAdmin principal to call the PlatformAdmin API with a short-lived Bearer access token. No offline_access / refresh (F13).'
        userConsentDisplayName: 'Access PlatformAdmin API'
        userConsentDescription: 'Allows you to call the PlatformAdmin API.'
        value: 'PlatformAdmin.Access'
        type: 'Admin'
        isEnabled: true
      }
    ]
  }
  appRoles: [
    {
      id: platformAdminAppRoleId
      displayName: 'PlatformAdmin'
      description: 'Membership via Entra group + PIM eligible (F3). Never a UserRole string (F18).'
      value: 'PlatformAdmin'
      allowedMemberTypes: [
        'User'
      ]
      isEnabled: true
    }
  ]
  // F13: intentionally empty — do NOT add offline_access or other delegated Graph scopes here.
  requiredResourceAccess: []
  tags: [
    'PlatformAdmin'
    'F13-no-refresh-token'
    'S2-templates-no-apply'
    'epic-1093'
  ]
}

resource adminSp 'Microsoft.Graph/servicePrincipals@v1.0' = {
  appId: adminApp.appId
  displayName: appDisplayName
  // Require assignment so only the PlatformAdmin group / eligible members can sign in.
  appRoleAssignmentRequired: true
  tags: [
    'WindowsAzureActiveDirectoryIntegratedApp'
    'PlatformAdmin'
    'F13-no-refresh-token'
  ]
}

output applicationClientId string = adminApp.appId
output applicationObjectId string = adminApp.id
output servicePrincipalId string = adminSp.id
output identifierUriOut string = identifierUri
output platformAdminAppRoleIdOut string = platformAdminAppRoleId
output f13NoRefreshTokenClaim string = 'F13-no-refresh-token'
