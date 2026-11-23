






















extension microsoftGraphV1

@description('Display name for the PlatformAdmin API / client app.')
param appDisplayName string = 'ArggonStores PlatformAdmin'

@description('Stable uniqueName for the application (idempotent key).')
param appUniqueName string = 'arggonstores-platform-admin-app'

@description('App ID URI — dedicated admin audience, separate from staff/storefront (F12).')
param identifierUri string = 'api://arggonstores-platform-admin'

@description('Web redirect URIs. Development may use localhost; Staging/Production MUST be HTTPS only with no localhost (P2-3).')
param webRedirectUris array = [
  'https://localhost:7201/signin-oidc'
]

@description('Stable GUID for the PlatformAdmin.Access delegated scope.')
param platformAdminScopeId string = 'a1000001-1093-4000-8000-000000000002'

resource adminApp 'Microsoft.Graph/applications@v1.0' = {
  uniqueName: appUniqueName
  displayName: appDisplayName
  description: 'Dedicated single-tenant PlatformAdmin audience (#1093 S2 / ADR-0010 F1 F12). Authz = groups claim (F3). F13: no admin refresh token.'
  signInAudience: 'AzureADMyOrg' 
  isFallbackPublicClient: false
  
  groupMembershipClaims: 'ApplicationGroup' 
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
  
  
  
  
  
  
  
  
  
  
  optionalClaims: {
    accessToken: [
      {
        name: 'groups'
        essential: true
      }
      {
        name: 'auth_time'
        essential: false
      }
      {
        name: 'amr'
        essential: false
      }
      {
        name: 'acrs'
        essential: false
      }
    ]
    idToken: [
      {
        name: 'groups'
        essential: true
      }
      {
        name: 'auth_time'
        essential: false
      }
      {
        name: 'amr'
        essential: false
      }
      {
        name: 'acrs'
        essential: false
      }
    ]
    saml2Token: []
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
  
  
  requiredResourceAccess: []
  tags: [
    'PlatformAdmin'
    'F13-no-refresh-token'
    'authz-groups-claim'
    'S2-templates-no-apply'
    'F5-step-up-optional-claims'
    'epic-1093'
  ]
}

resource adminSp 'Microsoft.Graph/servicePrincipals@v1.0' = {
  appId: adminApp.appId
  displayName: appDisplayName
  
  
  appRoleAssignmentRequired: false
  tags: [
    'WindowsAzureActiveDirectoryIntegratedApp'
    'PlatformAdmin'
    'F13-no-refresh-token'
    'authz-groups-claim'
  ]
}

output applicationClientId string = adminApp.appId
output applicationObjectId string = adminApp.id
output servicePrincipalId string = adminSp.id
output identifierUriOut string = identifierUri
output f13NoRefreshTokenClaim string = 'F13-no-refresh-token'
output authzModel string = 'groups-claim'
output groupMembershipClaimsOut string = 'ApplicationGroup'
output appRoleAssignmentRequiredOut bool = false
