# ACS Email setup (#1005), gated plan

Every step is **needs Gonzalo OK**. Nothing here has been run. IaC:
[`infra/email/acs-email.bicep`](../../infra/email/acs-email.bicep).

> ⚠️ **ACS Email retires after 2028-09-30**
> ([Microsoft retirement guide](https://learn.microsoft.com/en-us/azure/communication-services/acs-retirement-and-breaking-changes-guide)).
> **Decision (Gonzalo, 2026-11-04):** use ACS Email anyway, and plan a migration to
> another provider (e.g. SendGrid, via the existing `IEmailSender` / `Smtp` seam)
> before 2028-09-30. Tracked in **#1178**.

## ACS sender contract (implemented by PR #1180)

The Engineer owns `AcsEmailSender`, the `EmailProvider.Acs` enum value, its validation
**and the architecture test** (Application must not reference `Azure.Communication.*`)
in app PR **#1180**. This PR only provisions infrastructure.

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
- **Gate: `Email__Provider=Acs` must not be set until PR #1180 has merged** with:
  - (a) a deterministic idempotency key mapped to the ACS operation id
  - (b) retry only on 429/5xx/transport errors, with bounded backoff and no re-send on an
    ambiguous result
  - (c) tenant-scoped send records (`ITenantScoped`, no `IgnoreQueryFilters`, PII masked)
  - (d) the architecture test

  Without #1180, the host also fails startup on the unknown enum value.

## Steps

### 1. Deploy the Bicep, phase 1 (needs Gonzalo OK)

**Step 1 deploy pack (prepared, NOT run, needs Gonzalo OK):** exact commands, parameter
values, DNS records and cost estimate are in [`acs-email-deploy-pack.md`](./acs-email-deploy-pack.md).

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
4. **Before `enableAlerts=true` (verify table names):** diagnostics must be on and at
   least one smoke send done (step 5). Then confirm in the live Log Analytics workspace
   that both tables and the columns the alert queries use exist:

   ```kusto
   search * | where TimeGenerated > ago(1d) | distinct $table
   | where $table in ("ACSEmailSendMailOperational", "ACSEmailStatusUpdateOperational")

   ACSEmailStatusUpdateOperational
   | where TimeGenerated > ago(1d)
   | summarize count() by DeliveryStatus
   ```

   If a table or `DeliveryStatus` value doesn't match, fix the query in
   `acs-email.bicep` before enabling the alerts.
5. **Personal data:** the ACS log tables hold recipient email addresses. Before
   `enableDiagnostics=true`, confirm (a) the target Log Analytics workspace is in
   **Brazil South** (or another documented, approved region): check with
   `az monitor log-analytics workspace show --ids <workspaceId> --query location`,
   (b) its retention (target 30 days), and (c) that access is limited to platform
   admins. Do not enable diagnostics until all three are confirmed. See the inventory row in
   `docs/en/legal/personal-data-inventory.md` and
   `docs/es-AR/legal/inventario-bases-datos-personales.md`.
6. **Keys:** `disableLocalAuth: true` means access keys can't be used. Still keep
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

> ⚠️ **Once linked, keep `linkDomain=true` on every later re-apply.** Re-applying with
> `false` (the example default) unlinks the domain and breaks sending.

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

Only after **PR #1180 has merged** (required step; see the gate above).

**Durable path: set the `arggonstores-prod` variable group, then deploy.** `aspire deploy`
re-declares the API Container App env from the Aspire AppHost, so the AppHost is authoritative
and a value set with `az containerapp update` is wiped by the next deploy
([wipe statement](../../ArggonManager/docs/runbooks/payment-prod-verification.md): "A setting
changed only with `az containerapp update` is wiped by the next deploy"). Do **not** edit the
Container App env by hand. Set these non-secret variables in the **`arggonstores-prod`**
variable group (Azure DevOps → Pipelines → Library) and run the pipeline's `deployProd` step
(`deploy-prod.sh` forwards only the variables that are set; the AppHost injects only those, so
an unset group leaves `Email__Provider=Off` and the flags off):

| Variable group variable | API env var | Value |
|---|---|---|
| `EMAIL_PROVIDER` | `Email__Provider` | `Acs` |
| `EMAIL_ACS_ENDPOINT` | `Email__Acs__Endpoint` | Bicep output `acsEndpoint` |
| `EMAIL_FROM_ADDRESS` | `Email__FromAddress` | Bicep output `fromAddress` |
| `EMAIL_FROM_DISPLAY_NAME` | `Email__FromDisplayName` | `ArggonStores` |
| `AZURE_CLIENT_ID` | `EMAIL_AZURE_CLIENT_ID` (group var `AZURE_CLIENT_ID`) | client id of the API's user-assigned managed identity |
| `BILLING_ACUSE_EMAIL_DELIVERY_ENABLED` | `Billing__AcuseEmailDeliveryEnabled` | `true` only after the #1204 items below |
| `BILLING_CONSTANCIA_EMAIL_DELIVERY_ENABLED` | `Billing__ConstanciaEmailDeliveryEnabled` | `false` until #1184 + counsel |

`Billing__PublicAppBaseUrl` is already wired from `POS_ORIGIN` by the AppHost; it is not a
variable-group value. Then send a smoke email to a team inbox and check the headers for SPF,
DKIM and DMARC=pass. After the deploy, read the values back (they must match the group) and
deploy once more to confirm they survive:

```bash
az containerapp show -g ArggonStoresProd -n api \
  --query "properties.template.containers[].env[]" -o json \
  | jq -r '.[] | select(.name | test("^(Email__|Billing__|AZURE_CLIENT_ID)")) | "\(.name)=\(.value)"'
```

The API also logs a startup warning naming any missing email keys when a Billing email flag is
on (it never logs values and does not fail startup), so a half-configured group is visible in
the Container App logs.

- [ ] **`Billing__PublicAppBaseUrl` = the public origin (apex)** — `https://arggonstores.com` — before enabling `Billing__AcuseEmailDeliveryEnabled`, `Billing__ConstanciaEmailDeliveryEnabled` or `Billing__ConstanciaViewEnabled`. `deploy-prod.sh` wires it from `POS_ORIGIN`; **before the apex cutover it resolves to the SWA default host**, so read it back after the cutover deploy and confirm it equals the apex. An empty value emits a root-relative link that breaks in email. Re-read it after the deploy (`az containerapp show -g ArggonStoresProd -n api --query "properties.template.containers[].env[]" -o json | jq -r '.[] | select(.name=="Billing__PublicAppBaseUrl") | .value'`). Do not use the SWA default host or the Container App FQDN as the final value: the apex is canonical, `www` + `http` are 301s to it, and the SWA-host → apex move is a client-side redirect only.

To start sending the Disp. 954 art. 5 cancel **acuse** (código de trámite) in prod,
set `BILLING_ACUSE_EMAIL_DELIVERY_ENABLED=true` in the variable group and deploy — only
after the relevant [#1204](https://github.com/Arggon/ArggonStores/issues/1204) items are
closed (ACS domain + `EMAIL_PROVIDER=Acs`, Legal/counsel + Gonzalo OK, EmailMetrics).
Leave `BILLING_CONSTANCIA_EMAIL_DELIVERY_ENABLED=false` until the art. 10 ter
constancia sender and its #1204 blockers land (#1206).

### 6. DMARC tightening (needs Gonzalo OK at each stage)

1. Run `p=none` for 2–4 weeks and review the `rua` reports. All legitimate mail should
   align.
2. Move to `p=quarantine; pct=25`, then `pct=100` after 2 clean weeks.
3. Move to `p=reject` once reports stay clean.
4. Later: strict alignment with `adkim=s; aspf=s`, once reports show every sender aligns
   exactly with `<domain>`.

## Rollback

Set `EMAIL_PROVIDER=Off` in the `arggonstores-prod` variable group and deploy: the AppHost is
authoritative for the Container App env and a manual `az containerapp update` is wiped by the
next deploy. To switch back to `Acs`, the #1180 gate above must still hold. Removing the
resources is a separate, destructive step that needs Gonzalo's OK.
