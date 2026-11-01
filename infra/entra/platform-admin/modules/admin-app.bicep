// #1093 S2 — Single-tenant PlatformAdmin app registration + service principal.
// DO NOT deploy from this PR. S2-apply waits for Gonzalo's OK.
//
// === Authz model (ADR-0010 F3 — ONE model, complete) ===
// Membership = Entra **security group claim** on the dedicated admin scheme:
//   - groupMembershipClaims: ApplicationGroup (assigned groups only — avoids overage)
//   - optionalClaims emit `groups` (object ids only; no display-name claim),
//     plus F5 step-up claims on the access token: `auth_time`, `amr`, `acrs`
//     (Architect H2 / #1093). `acrs` still only appears when CA auth-context
//     was satisfied and the client requested the claim (see runbook).
//   - At S2-apply: assign the PlatformAdmin group to this enterprise app
//     (appRoleId zero GUID) so the OID is emitted — see graph-payloads/
//     assign-group-to-enterprise-app.json
//   - appRoleAssignmentRequired: false (assignment is for claim emission only;
//     authz is still groups ∋ PlatformAdmin:GroupId, not an app-role check)
//   - S1 API policy PlatformAdmin MUST require: scheme == admin AND
//     groups claim contains configured PlatformAdmin:GroupId (never UserRole / IsInRole)
//   - `groups` contains GroupId ONLY while PIM activation is active
// No PlatformAdmin app role is defined (removed — avoid roles-claim footgun).
//
// F13: NO long-lived refresh token (access-token-only ≤ 15 min, F6).
// L3 / Security P3: confidential client uses certificate or federated credential
// at S2-apply — NEVER a client secret.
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
  signInAudience: 'AzureADMyOrg' // F12: single-tenant only
  isFallbackPublicClient: false
  // F3 / M1: emit security group object ids in tokens for the PlatformAdmin group check.
  groupMembershipClaims: 'ApplicationGroup' // assigned groups only (Architect M1 / Reviewer L1)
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
  // F5 / Architect H2 (#1093): RequireRecentStepUp reads auth_time + MFA amr
  // and/or matching acrs from the admin access token. Without auth_time the
  // API fail-closes every PlatformAdmin call once Enabled=true.
  // amr: request explicitly so SPA/public-client shapes and v2 access tokens
  // keep Authentication Method References (MS optional-claims reference).
  // acrs: optionalClaims registration alone does not mint the claim — the
  // client must request the auth context (claims challenge / MSAL) and CA
  // must have granted that ACR (graph-payloads/authentication-context.json +
  // conditional-access-policy.json). Record live ACR id in
  // PlatformAdmin:AuthenticationContext at S2-apply.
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
  // No appRoles — authz is groups claim only (Architect H1 nit).
  // F13: intentionally empty — do NOT add offline_access.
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
  // false: authorization is the groups claim (F3), not an app-role assignment.
  // true would block every sign-in until a group→app-role assignment existed (Reviewer M1).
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
