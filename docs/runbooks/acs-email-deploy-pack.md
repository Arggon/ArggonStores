# ACS Email: step 1 deploy pack (#1005, 1005a)

> **Prepared, NOT run. Needs Gonzalo's OK before any command here is executed.**
> Prepared 2026-11-04 against `dev` @ `61d67454` (PR #1176 merged). Nothing has been
> deployed, no DNS record exists, and no Azure resource was created.
> Read the gate in [`acs-email-setup.md`](./acs-email-setup.md) first: PR #1180 must be
> merged before `Email__Provider=Acs` is set, but the infra below can be applied earlier.

## Target (looked up read-only, 2026-11-04)

| Item | Value |
|---|---|
| Resource group | `ArggonStoresProd` (brazilsouth) |
| API host | the Compose stack's `api` service on the production host (the ACA identity of the previous deployment is retired) |
| Log Analytics workspace | `acaenvlaw-zte5gyclyjcfe`: **brazilsouth**, retention **30 days** (satisfies the step 1.5 region and retention checks; still confirm at apply time) |
| Action group | none found in the subscription: create one (separate OK) before `enableAlerts=true` |

## Parameters

| Param | Default | Proposed for pass 1 | Needs Gonzalo? |
|---|---|---|---|
| `enableAcsEmail` | `false` | `true` | **Yes**: the go decision itself |
| `namePrefix` | (required) | `arggonstores-prod` | No |
| `customDomainName` | (required) | `mail.<domain>`, e.g. `mail.arggonstores.com` | **Yes**: subdomain (recommended: isolates reputation, keeps apex SPF/DMARC untouched) vs apex `<domain>`; also which domain |
| `dataLocation` | `Brazil` | `Brazil` | No (Security: Brazil) |
| `apiPrincipalId` | `''` | principalId of `api_identity-zte5gyclyjcfe` | No |
| `senderUsername` | `noreply` | `noreply` | **Yes**: from address (`noreply@` vs e.g. `avisos@`, `facturacion@`) |
| `senderDisplayName` | `ArggonStores` | `ArggonStores` | **Yes**: display name |
| `linkDomain` | `false` | `false` (pass 1), `true` (pass 2, then forever) | No: follows the flow |
| `enableDiagnostics` | `false` | `true` | **Yes**: PII in logs (recipient emails); region/retention already OK |
| `logAnalyticsWorkspaceId` | `''` | resource id of `acaenvlaw-zte5gyclyjcfe` | No |
| `enableAlerts` | `false` | `false` | **Yes** (later, once an action group exists and step 1.4 KQL passes) |
| `actionGroupId` | `''` | `''` | **Yes**: who gets paged |
| `failedDeliveryThreshold` | `5` | `5` | Optional |
| `suppressedDeliveryThreshold` | `10` | `10` | Optional |
| `tags` | `{}` | `{}` | No |

## Commands (do not run without OK)

```bash
RG=ArggonStoresProd
DOMAIN=mail.<domain>          # Gonzalo's choice
API_PRINCIPAL_ID=$(az identity show -g "$RG" -n api_identity-zte5gyclyjcfe --query principalId -o tsv)
LAW_ID=$(az monitor log-analytics workspace show -g "$RG" -n acaenvlaw-zte5gyclyjcfe --query id -o tsv)

# Preview first (no changes)
az deployment group what-if -g "$RG" -f infra/email/acs-email.bicep \
  -p enableAcsEmail=true namePrefix=arggonstores-prod customDomainName="$DOMAIN" \
     dataLocation=Brazil apiPrincipalId="$API_PRINCIPAL_ID" \
     senderUsername=noreply senderDisplayName=ArggonStores \
     linkDomain=false enableDiagnostics=true logAnalyticsWorkspaceId="$LAW_ID" \
     enableAlerts=false

# Pass 1: create resources, domain NOT linked
az deployment group create -g "$RG" -n acs-email-pass1 -f infra/email/acs-email.bicep \
  -p enableAcsEmail=true namePrefix=arggonstores-prod customDomainName="$DOMAIN" \
     dataLocation=Brazil apiPrincipalId="$API_PRINCIPAL_ID" \
     senderUsername=noreply senderDisplayName=ArggonStores \
     linkDomain=false enableDiagnostics=true logAnalyticsWorkspaceId="$LAW_ID" \
     enableAlerts=false

# Read the DNS values Azure generated
az deployment group show -g "$RG" -n acs-email-pass1 \
  --query properties.outputs.domainVerificationRecords.value -o json
```

Pass 2, only after Domain, SPF, DKIM and DKIM2 all show **Verified** in the portal:
run the same `create` command with `-n acs-email-pass2` and `linkDomain=true`. From then
on, **every** re-apply keeps `linkDomain=true` (false unlinks the domain and breaks sending).

## DNS records (needs a separate OK; values in `<>` come from `domainVerificationRecords`)

| Type | Host | Value |
|---|---|---|
| TXT | `<DOMAIN>` | `ms-domain-verification=<generated>` |
| TXT (SPF) | `<DOMAIN>` | `v=spf1 include:spf.protection.outlook.com -all` (merge into any existing SPF; only one SPF record per host) |
| CNAME | `selector1-azurecomm-prod-net._domainkey.<DOMAIN>` | `selector1-azurecomm-prod-net._domainkey.azurecomm.net` (use the generated value) |
| CNAME | `selector2-azurecomm-prod-net._domainkey.<DOMAIN>` | `selector2-azurecomm-prod-net._domainkey.azurecomm.net` (use the generated value) |
| TXT (DMARC) | `_dmarc.<DOMAIN>` | `v=DMARC1; p=none; rua=mailto:dmarc@<domain>` (mailbox to be chosen; tighten per setup step 6) |

## Monthly cost estimate (dated 2026-11-04, Azure Retail Prices API, USD)

ACS Email: **$0.00025 per email + $0.00012 per MB** transferred, no free tier. Assumes
~50 KB per transactional email (about 0.05 MB).

| Volume / month | Emails | Data (≈0.05 MB each) | Total |
|---|---|---|---|
| 1,000 | $0.25 | $0.006 | **≈ $0.26** |
| 10,000 | $2.50 | $0.06 | **≈ $2.56** |
| 50,000 | $12.50 | $0.30 | **≈ $12.80** |

If `enableDiagnostics=true`: ACS log rows land in `acaenvlaw-zte5gyclyjcfe` and bill at that
workspace's Log Analytics ingestion rate (Pay-As-You-Go, about $2.30–2.76 per GB in Brazil South;
check the current price). At ~1–2 KB of logs per email, 50k emails is roughly 0.1 GB, so
**under $1/month**. Retention stays within the 30 days already set. The Communication Service,
the Email service, the domain and the role assignment have no standing cost.
