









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
  
  
  isAssignableToRole: true
}

output groupId string = adminGroup.id
output groupUniqueNameOut string = groupUniqueName
output isAssignableToRoleOut bool = true
