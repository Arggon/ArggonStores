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
role (RG-assignable) and assign it **directly** to the API identity, scoped to the ACS
resource only. Group-based assignments don't work for ACS with managed identities.
The `EmailServices/write` action is only needed for SMTP auth, which we don't use.

Sources:
- https://learn.microsoft.com/en-us/samples/azure-samples/communication-services-dotnet-quickstarts/email-sample-send-email-with-managed-identity/
- https://learn.microsoft.com/en-us/azure/communication-services/quickstarts/email/send-email-smtp/smtp-authentication

## Retirement notice

Microsoft lists **ACS Email as retiring on 2028-09-30**. It is in maintenance mode, and
Microsoft recommends not onboarding new solutions:
https://learn.microsoft.com/en-us/azure/communication-services/acs-retirement-and-breaking-changes-guide

Keep all callers on `IEmailSender` so the provider can be swapped (e.g. back to `Smtp`).
