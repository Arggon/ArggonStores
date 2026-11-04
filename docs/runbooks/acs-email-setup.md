# ACS Email setup (#1005), gated plan

Every step is **needs Gonzalo OK**. Nothing here has been run. IaC:
[`infra/email/acs-email.bicep`](../../infra/email/acs-email.bicep).

> ⚠️ **ACS Email retires after 2028-09-30**
> ([Microsoft retirement guide](https://learn.microsoft.com/en-us/azure/communication-services/acs-retirement-and-breaking-changes-guide)).
> **Decision (Gonzalo, 2026-11-04):** use ACS Email anyway, and plan a migration to
> another provider (e.g. SendGrid, via the existing `IEmailSender` / `Smtp` seam)
> before 2028-09-30. Tracked in **#1178**.

## ACS sender contract (for the Engineer's #1005b app PR)

The Engineer owns `AcsEmailSender`, the `EmailProvider.Acs` enum value and its
validation, in a separate app PR (#1005b). This PR only provisions infrastructure.

| Key | Values | Secret? |
|---|---|---|
| `Email__Provider` | `Off` (default; CI and any env that must not send), `Smtp` (Aspire local sink in dev), `Acs` (**prod only**) | no |
| `Email__Acs__Endpoint` | Bicep output `acsEndpoint` (`https://<name>.<geo>.communication.azure.com`) | no |
| `Email__FromAddress` | Bicep output `fromAddress` (e.g. `noreply@<domain>`) | no |
| `Email__FromDisplayName` | optional, e.g. `ArggonStores` | no |
| `AZURE_CLIENT_ID` | client id of the API's user-assigned managed identity | no |

- **Auth:** `DefaultAzureCredential`, which picks up the managed identity through
  `AZURE_CLIENT_ID`. There is no connection string or access key, and nothing goes in
  Key Vault. The Bicep sets `disableLocalAuth: true`, so keys can't be used at all.
- **Adapter boundary (Architect M2):**
  - `AcsEmailSender` lives only in `Infrastructure/Emailing`.
  - No `Azure.Communication.*` types appear outside it. Callers depend on `IEmailSender`,
    and ACS outcomes and errors map to `EmailSendResult`.
  - It's selected only through DI on `EmailProvider.Acs`, with config under `Email:Acs:*`.
  - This keeps the #1178 swap to a config change plus a new adapter.
- **Order matters:** don't set `Email__Provider=Acs` anywhere until #1005b has merged,
  or the host will fail startup on the unknown enum value.

## Steps

### 1. Deploy the Bicep, phase 1 (needs Gonzalo OK)

1. **Access:** grant the operator **time-bound (PIM/JIT) User Access Administrator**
   scoped to the target RG. It's needed to create the custom role and its assignment.
   Don't use standing Owner.
2. **Parameters:** fill a copy of `infra/email/acs-email.example.parameters.json` with:
   - `enableAcsEmail=true`
   - the real `customDomainName`
   - `apiPrincipalId`: the API identity's object id
   - `linkDomain=false`
3. **Apply:** run `az deployment group what-if`, then create.
   - Optional: set `enableDiagnostics=true` with the existing Log Analytics
     `logAnalyticsWorkspaceId`, which sends ACS Email send, delivery-status and engagement
     logs there.
   - Turn on `enableAlerts=true` plus `actionGroupId` only after a separate OK. It adds
     failed/bounced and suppression-spike alerts.
4. **Keys:** `disableLocalAuth: true` means access keys can't be used. Still keep
   Owner/Contributor on this RG limited to the platform admins.

Cost, list price as of 2026-11-04, pay-per-use: $0.00025 per email plus $0.00012 per MB
([pricing](https://azure.microsoft.com/en-us/pricing/details/communication-services/)).

### 2. DNS records (needs Gonzalo OK)

Take the exact values from the portal ("Provision domains → Configure") or from the
`domainVerificationRecords` output.

| Type | Host | Value |
|---|---|---|
| TXT | `<domain>` | `ms-domain-verification=<value from Azure>` |
| TXT (SPF) | `<domain>` | `v=spf1 include:spf.protection.outlook.com -all` (merge with an existing SPF; keep a single SPF record) |
| CNAME | `selector1-azurecomm-prod-net._domainkey.<domain>` | portal value |
| CNAME | `selector2-azurecomm-prod-net._domainkey.<domain>` | portal value |
| TXT | `_dmarc.<domain>` | `v=DMARC1; p=none; rua=mailto:dmarc@<org-domain>; fo=1` |

**Before publishing DMARC:**
- **Report mailbox:** make sure the `rua` mailbox (e.g. `dmarc@<org-domain>`) **exists and
  is monitored**, or use an external aggregator. Otherwise reports are lost. If `rua`
  points at a different domain, that domain must publish
  `<domain>._report._dmarc.<rua-domain> TXT "v=DMARC1"`.
- **Parent domain policy:** if `<domain>` is a subdomain, check the parent's `_dmarc`
  record for `sp=`. It determines what the subdomain inherits when it has no record of
  its own. Publish the subdomain's own record so its policy is explicit.

### 3. Verify the domain and link it, phase 2 (needs Gonzalo OK)

1. In the portal, verify Domain, SPF, DKIM and DKIM2. All four must show **Verified**.
2. Re-apply the same parameters with `linkDomain=true`. This only changes parameters;
   don't edit the IaC.

### 4. Sending-limit increase (needs Gonzalo OK; draft only, not submitted)

New resources start with low per-minute and per-hour quotas. As of 2026-11-04, Microsoft
handles quota requests during the retirement period case by case.

> **Subject:** ACS Email sending quota increase for `<acs-resource-name>`
>
> **Body:** We send transactional email only: trial reminders, pre-renewal notices,
> cancellation acknowledgments (within 24h), purge and DPA notices, and fiscal
> constancias, for an Argentine SaaS. The domain `<domain>` is verified with SPF, DKIM
> and DMARC. Expected volume is ~1k–10k emails a month, peaking at ~50k, with no
> marketing traffic. We request ~100 emails per minute and ~1,000 per hour. Bounces are
> handled through the ACS suppression list.

### 5. App rollout (needs Gonzalo OK)

Only after #1005b has merged: set the contract above on the prod API Container App.
Then send a smoke email to a team inbox and check the headers for SPF, DKIM and
DMARC=pass.

### 6. DMARC tightening (needs Gonzalo OK at each stage)

1. Run `p=none` for 2–4 weeks and review the `rua` reports. All legitimate mail should
   align.
2. Move to `p=quarantine; pct=25`, then `pct=100` after 2 clean weeks.
3. Move to `p=reject` once reports stay clean.
4. Later: strict alignment with `adkim=s; aspf=s`, once reports show every sender aligns
   exactly with `<domain>`.

## Rollback

Set `Email__Provider=Off`, which stops sends without a redeploy. Removing the resources
is a separate, destructive step that needs Gonzalo's OK.
