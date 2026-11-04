# ACS Email setup (#1005), gated plan

Every step is **needs Gonzalo OK**. Nothing here has been run. IaC:
[`infra/email/acs-email.bicep`](../../infra/email/acs-email.bicep).

> ⚠️ **ACS Email retires after 2028-09-30**
> ([Microsoft retirement guide](https://learn.microsoft.com/en-us/azure/communication-services/acs-retirement-and-breaking-changes-guide)).
> **Decision (Gonzalo, 2026-11-04):** use ACS Email anyway, and plan a migration to
> another provider (e.g. SendGrid, via the existing `IEmailSender` / `Smtp` seam)
> before 2028-09-30. Tracked as a follow-up.

## App config contract

Dev and CI stay `Off`, or `Smtp` against the Aspire local sink. Only prod uses `Acs`.

| Key | Prod value | Secret? |
|---|---|---|
| `Email__Provider` | `Acs` (enum: `Off` default, `Smtp`, `Acs`) | no |
| `Email__Acs__Endpoint` | Bicep output `acsEndpoint` (`https://<name>.<geo>.communication.azure.com`) | no |
| `Email__FromAddress` | Bicep output `fromAddress` (e.g. `noreply@mail.<domain>`) | no |
| `Email__FromDisplayName` | optional, e.g. `ArggonStores` | no |
| `AZURE_CLIENT_ID` | client id of the API user-assigned managed identity | no |

- **Auth:** `DefaultAzureCredential` with the managed identity. **No connection string,
  no access key, nothing in Key Vault.**
- **Order matters:** `Acs`, `AcsEmailSender` and their validation come in the Engineer's
  separate app PR. **Don't set `Email__Provider=Acs` until that PR has merged**, or startup
  will fail on the unknown enum value.

## Steps

### 1. Deploy the Bicep (needs Gonzalo OK)

Fill a copy of `infra/email/acs-email.example.parameters.json` with:
- `enableAcsEmail=true`
- the real `customDomainName`
- `apiPrincipalId`: the API identity's object id

Run `az deployment group what-if` first, then create. Creating the custom role needs
Owner or User Access Administrator on the resource group.

The Communication Service only links to a **verified** domain. If the first apply fails
on `linkedDomains`, apply with the link commented out, verify the domain (step 3), then
re-apply. Cost is pay-per-use: $0.00025 per email plus $0.00012 per MB.

### 2. DNS records (needs Gonzalo OK)

Take the exact values from the portal ("Provision domains → Configure") or from the
`domainVerificationRecords` output.

| Type | Host | Value |
|---|---|---|
| TXT | `<domain>` | `ms-domain-verification=<value from Azure>` |
| TXT (SPF) | `<domain>` | `v=spf1 include:spf.protection.outlook.com -all` (merge with an existing SPF; keep a single SPF record) |
| CNAME | `selector1-azurecomm-prod-net._domainkey.<domain>` | `selector1-azurecomm-prod-net._domainkey.azurecomm.net` (use the portal value) |
| CNAME | `selector2-azurecomm-prod-net._domainkey.<domain>` | `selector2-azurecomm-prod-net._domainkey.azurecomm.net` (use the portal value) |
| TXT | `_dmarc.<domain>` | `v=DMARC1; p=none; rua=mailto:dmarc@<domain>; fo=1` |

### 3. Verify the domain (needs Gonzalo OK)

In the portal, verify Domain, SPF, DKIM and DKIM2. All four must show **Verified**.
Then link the domain (re-apply step 1 if needed).

### 4. Sending-limit increase (needs Gonzalo OK; draft only, not submitted)

New resources start with low per-minute and per-hour quotas. During the retirement
period, quota requests are handled case by case.

> **Subject:** ACS Email sending quota increase for `<acs-resource-name>`
>
> **Body:** We send transactional email only: trial reminders, pre-renewal notices,
> cancellation acknowledgments (within 24h), purge and DPA notices, and fiscal
> constancias, for an Argentine SaaS. The domain `<domain>` is verified with SPF, DKIM
> and DMARC. Expected volume is ~1k–10k emails a month, peaking at ~50k, with no
> marketing traffic. We request ~100 emails per minute and ~1,000 per hour. Bounce
> handling uses the ACS suppression list. Opt-in is implied by the merchant account
> relationship.

### 5. App rollout (needs Gonzalo OK)

Only after the Engineer's app PR has merged: set the config contract above on the prod
API Container App. Then send a smoke email to a team inbox and check the headers for
SPF, DKIM and DMARC=pass.

### 6. DMARC tightening (needs Gonzalo OK at each stage)

1. Run `p=none` for 2–4 weeks and review `rua` reports. All legitimate mail should align
   (ACS plus any M365 or other senders).
2. Move to `p=quarantine; pct=25`, then `pct=100` after 2 clean weeks.
3. Move to `p=reject` once reports stay clean.

## Rollback

Set `Email__Provider=Off`, which stops sends without a redeploy. Removing the resources
is a separate, destructive step that needs Gonzalo's OK.
