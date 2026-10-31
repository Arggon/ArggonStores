// =============================================================================
// #1093 S2 — PlatformAdmin Entra IaC (templates only — DO NOT APPLY)
// =============================================================================
// Slice: design-729-slice-plan S2 / task-1093-s2-entra-templates
// Spec:  ADR-0010 PlatformAdmin amendment (F1–F13, F3/F4/F9/F10/F12)
//
// This file is offline-validated with `az bicep build` only.
// S2-apply (tenant create) and Entra ID P2 licence cost NEED GONZALO'S OK.
// Do not run az deployment, what-if against the tenant, or Graph create from CI.
//
// F13 (verifiable at S2-apply): there is NO admin refresh token.
// Prefer access-token-only ≤ 15 minutes (F6). See modules/admin-app.bicep tags
// and docs/runbooks/platformadmin-entra.md §F13.
//
// Graph Bicep covers: security group, app registration, service principal.
// Not yet in Graph Bicep (see graph-payloads/ + runbook): PIM eligible,
// Conditional Access + ACR placeholder, token-lifetime policy, break-glass
// user (manual — never put passwords in IaC), quarterly review procedure.
// Diagnostics → Log Analytics: diagnostics/entra-signins-to-law.bicep
// =============================================================================

extension microsoftGraphV1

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

@description('Web redirect URIs for the confidential admin client.')
param webRedirectUris array = [
  'https://localhost:7201/signin-oidc'
]

@description('Stable GUID for the PlatformAdmin app role.')
param platformAdminAppRoleId string = 'a1000001-1093-4000-8000-000000000001'

@description('Stable GUID for the PlatformAdmin.Access scope.')
param platformAdminScopeId string = 'a1000001-1093-4000-8000-000000000002'

@description('MUST stay false in checked-in params and CI. S2-apply may flip only after Gonzalo OK. Bicep cannot block portal clicks — runbook + PR rules enforce no-apply.')
param allowTenantApply bool = false

// allowTenantApply is intentionally unused by resources: it exists so params files and
// S2-apply checklists make the Gonzalo gate visible in diffs. Never set true in-repo.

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
output s2ApplyRequiresGonzaloOk string = 'S2-apply and Entra ID P2 licence cost need Gonzalo OK — do not deploy from this PR.'
// Echo the gate so the param is referenced (and visible in deployment outputs if ever applied).
output allowTenantApplyOut bool = allowTenantApply
