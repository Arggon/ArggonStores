// #1093 S2 — PlatformAdmin Entra security group (Graph Bicep).
// DO NOT deploy from this PR. S2-apply waits for Gonzalo's OK (Entra create + P2 licence).
//
// Authz model (F3 / Reviewer M1): membership is an Entra **security group claim**
// (`groups` contains PlatformAdmin:GroupId). PIM eligible only — never permanent active.
//
// P2-2 (Security): role-assignable at create + restricted owners.
// Graph Bicep **cannot deploy** `isAssignableToRole: true` groups (Learn limitation).
// S2-apply MUST create this group via graph-payloads/role-assignable-group.json
// (same shape). This module keeps the declared intent for review / offline build.
extension microsoftGraphV1

@description('Display name for the PlatformAdmin security group.')
param groupDisplayName string = 'ArggonStores PlatformAdmin'

@description('Stable uniqueName (idempotent key across applies).')
param groupUniqueName string = 'arggonstores-platform-admin'

@description('mailNickname (ASCII, no spaces).')
param mailNickname string = 'arggonstores-platform-admin'

resource adminGroup 'Microsoft.Graph/groups@v1.0' = {
  uniqueName: groupUniqueName
  displayName: groupDisplayName
  description: 'PlatformAdmin security group (ADR-0010 F3). Membership is PIM eligible only — never permanent active. Claimed via groups claim on the dedicated admin scheme (F1/F18). Role-assignable (Security P2-2); owners set at S2-apply via graph-payload — never commit owner object ids.'
  mailEnabled: false
  securityEnabled: true
  mailNickname: mailNickname
  visibility: 'Private'
  // Immutable at create. Deploy via graph-payloads/role-assignable-group.json at S2-apply
  // (Graph Bicep cannot deploy role-assignable groups — see README).
  isAssignableToRole: true
}

output groupId string = adminGroup.id
output groupUniqueNameOut string = groupUniqueName
output isAssignableToRoleOut bool = true
