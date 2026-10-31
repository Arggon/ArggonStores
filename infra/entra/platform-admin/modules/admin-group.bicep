// #1093 S2 — PlatformAdmin Entra security group (Graph Bicep).
// DO NOT deploy from this PR. S2-apply waits for Gonzalo's OK (Entra create + P2 licence).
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
  description: 'PlatformAdmin security group (ADR-0010 F3). Membership is PIM eligible only — never permanent active. Claimed by the dedicated admin scheme (F1/F18).'
  mailEnabled: false
  securityEnabled: true
  mailNickname: mailNickname
}

output groupId string = adminGroup.id
output groupUniqueNameOut string = groupUniqueName
