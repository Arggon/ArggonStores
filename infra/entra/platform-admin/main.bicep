// =============================================================================
// #1093 S2 — PlatformAdmin Entra IaC (templates only — DO NOT APPLY)
// =============================================================================
// Authz model (F3 / Reviewer M1): **groups claim** only.
//   groupMembershipClaims=SecurityGroup; appRoleAssignmentRequired=false;
//   S1 policy: admin scheme + groups contains PlatformAdmin:GroupId (never UserRole).
// S2-apply + Entra ID P2 licence cost NEED GONZALO'S OK.
// =============================================================================

extension microsoftGraphV1

@description('Deployment tier. Staging/Production refuse localhost redirect URIs (Security P2-3).')
@allowed([
  'Development'
  'Staging'
  'Production'
])
param deploymentTier string = 'Development'

@description('PlatformAdmin security group display name.')
param groupDisplayName string = 'ArggonStores PlatformAdmin'

@description('Stable uniqueName for the PlatformAdmin security group.')
param groupUniqueName string = 'arggonstores-platform-admin'

@description('mailNickname for the PlatformAdmin security group.')
param groupMailNickname string = 'arggonstores-platform-admin'

@description('PlatformAdmin app display name.')
param appDisplayName string = 'ArggonStores PlatformAdmin'

@description('Stable uniqueName for the PlatformAdmin application.')
param appUniqueName string = 'arggonstores-platform-admin-app'

@description('Dedicated admin App ID URI (audience). Separate from staff/storefront.')
param identifierUri string = 'api://arggonstores-platform-admin'

@description('Web redirect URIs. Localhost allowed only when deploymentTier=Development (P2-3).')
param webRedirectUris array = [
  'https://localhost:7201/signin-oidc'
]

@description('Stable GUID for the PlatformAdmin app role (documentation only).')
param platformAdminAppRoleId string = 'a1000001-1093-4000-8000-000000000001'

@description('Stable GUID for the PlatformAdmin.Access scope.')
param platformAdminScopeId string = 'a1000001-1093-4000-8000-000000000002'

@description('MUST stay false in checked-in params and CI. S2-apply may flip only after Gonzalo OK.')
param allowTenantApply bool = false

// P2-3: Staging/Production must not include localhost / loopback redirects.
var localhostRedirectHits = filter(
  webRedirectUris,
  uri => contains(toLower(string(uri)), 'localhost') || contains(toLower(string(uri)), '127.0.0.1')
)
assert noLocalhostOutsideDevelopment = deploymentTier == 'Development' || length(localhostRedirectHits) == 0

module adminGroup 'modules/admin-group.bicep' = {
  name: 'platformAdminGroup'
  params: {
    groupDisplayName: groupDisplayName
    groupUniqueName: groupUniqueName
    mailNickname: groupMailNickname
  }
}

module adminApp 'modules/admin-app.bicep' = {
  name: 'platformAdminApp'
  params: {
    appDisplayName: appDisplayName
    appUniqueName: appUniqueName
    identifierUri: identifierUri
    webRedirectUris: webRedirectUris
    platformAdminAppRoleId: platformAdminAppRoleId
    platformAdminScopeId: platformAdminScopeId
  }
}

output platformAdminGroupId string = adminGroup.outputs.groupId
output platformAdminApplicationClientId string = adminApp.outputs.applicationClientId
output platformAdminApplicationObjectId string = adminApp.outputs.applicationObjectId
output platformAdminServicePrincipalId string = adminApp.outputs.servicePrincipalId
output platformAdminIdentifierUri string = adminApp.outputs.identifierUriOut
output platformAdminAppRoleIdOut string = adminApp.outputs.platformAdminAppRoleIdOut
output f13NoRefreshTokenClaim string = adminApp.outputs.f13NoRefreshTokenClaim
output authzModel string = adminApp.outputs.authzModel
output groupMembershipClaimsOut string = adminApp.outputs.groupMembershipClaimsOut
output appRoleAssignmentRequiredOut bool = adminApp.outputs.appRoleAssignmentRequiredOut
output deploymentTierOut string = deploymentTier
output allowTenantApplyOut bool = allowTenantApply
output s2ApplyRequiresGonzaloOk string = 'S2-apply and Entra ID P2 licence cost need Gonzalo OK — do not deploy from this PR.'
