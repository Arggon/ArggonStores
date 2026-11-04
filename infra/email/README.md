# ACS Email (#1005)

`acs-email.bicep` provisions the Email Communication Service, a **customer-managed**
custom domain (no Azure-managed domain), a sender username, a Communication Service
linked to the domain, and a custom least-privilege role assigned to the API Container
App's managed identity.

- **Off by default:** `enableAcsEmail=false` means a deploy creates nothing.
- **IaC-only:** no pipeline applies it. Every apply step needs Gonzalo's OK
  ([runbook](../../docs/runbooks/acs-email-setup.md)).
- **No secrets:** no connection string or key output. The app authenticates with
  `DefaultAzureCredential`.
- **Validate locally:** `az bicep build --file infra/email/acs-email.bicep`

## Role choice

No built-in role narrower than **Contributor** covers ACS email send with Entra ID.
Microsoft's managed-identity email sample documents "Contributor or a custom role with
`Microsoft.Communication/CommunicationServices/Read` and `/Write`". We define that custom
role (RG-assignable, since a definition can't reliably be scoped to a resource created in the same deployment) and assign it **directly** to the API identity, scoped to the ACS
resource only. Group-based assignments don't work for ACS with managed identities.
The `EmailServices/write` action is only needed for SMTP auth, which we don't use.

`CommunicationServices/Write` is control-plane: it also lets the identity modify the ACS resource itself (e.g. linked domains). No send-only data action exists today; revisit if Microsoft adds one.

Sources:
- https://learn.microsoft.com/en-us/samples/azure-samples/communication-services-dotnet-quickstarts/email-sample-send-email-with-managed-identity/
- https://learn.microsoft.com/en-us/azure/communication-services/quickstarts/email/send-email-smtp/smtp-authentication

## Parameters (all off by default)

| Param | Purpose |
|---|---|
| `enableAcsEmail` | master switch |
| `linkDomain` | phase 2: link the domain once it's Verified, so no IaC hand-editing |
| `enableDiagnostics` + `logAnalyticsWorkspaceId` | send ACS Email logs to the existing Log Analytics workspace |
| `enableAlerts` + `actionGroupId` | failed/bounced and suppression-spike alerts (same convention as `infra/monitoring`) |

`disableLocalAuth: true`: access keys are disabled, so only Entra auth works.

The ACS sender contract (config keys, auth, adapter boundary) is in the
[runbook](../../docs/runbooks/acs-email-setup.md#acs-sender-contract-for-the-engineers-1005b-app-pr).

CI runs `scripts/ci/bicep-build-email.sh`, a build and lint only, in the `merge-pr-harness` job.

## Retirement notice

Microsoft lists **ACS Email as retiring on 2028-09-30**. It is in maintenance mode, and
Microsoft recommends not onboarding new solutions:
https://learn.microsoft.com/en-us/azure/communication-services/acs-retirement-and-breaking-changes-guide

Gonzalo chose ACS on 2026-11-04. The migration must land before **2028-09-30** and is tracked in **#1178**. Keep all callers on `IEmailSender` so the provider can be swapped.
