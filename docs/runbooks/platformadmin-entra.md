# PlatformAdmin Entra (#1093 S2 / S2-apply)

Templates: [`infra/entra/platform-admin/`](../../infra/entra/platform-admin/).
Spec: [ADR-0010 PlatformAdmin amendment](../../ArggonManager/docs/adr/0010-catalog-product-ownership.md).
Plan: [design-729-slice-plan.md](../../ArggonManager/docs/design/design-729-slice-plan.md).

## Status

| Slice | State |
|---|---|
| **S2 — templates** | Checked into git. Offline `az bicep build` only. |
| **S2-apply — tenant create** | **Blocked** on **Gonzalo's OK** (Entra object create + **Entra ID P2** licence cost). |
| **P2 licence cost** | Open decision 1 — **needs Gonzalo's OK**. Do not buy or assume a licence from automation. |

Do **not** run `az deployment`, `what-if` against the tenant, Graph `POST`, or
portal creates from the S2 templates PR or from CI.

## F13 — there is no admin refresh token

**Binding (ADR-0010 F13):** PlatformAdmin issues **no long-lived refresh
tokens**. Prefer access-token-only (≤ 15 minutes, F6). If a refresh is ever
unavoidable, it must also be ACR-gated and short-lived. Continuous Access
Evaluation is preferred when available.

S2 templates encode this so **S2-apply can check** it:

- App tag `F13-no-refresh-token`
- `requiredResourceAccess: []` (no `offline_access`)
- `isFallbackPublicClient: false`
- Implicit id/access token issuance disabled
- `graph-payloads/token-lifetime-policy.json` sets access token lifetime to
  **15 minutes** and lists the F13 verification checklist

## What S2 templates cover

| Artifact | Path | ADR |
|---|---|---|
| Security group | `modules/admin-group.bicep` | F3 |
| Single-tenant admin app + SP | `modules/admin-app.bicep` | F1, F12, F13 |
| Composition + no-apply param | `main.bicep` (`allowTenantApply=false`) | — |
| ACR placeholder payload | `graph-payloads/authentication-context.json` | F4 |
| CA policy payload | `graph-payloads/conditional-access-policy.json` | F4, F5 |
| PIM eligible payload | `graph-payloads/pim-eligible-assignment.json` | F3 |
| Token lifetime / F13 check | `graph-payloads/token-lifetime-policy.json` | F6, F13 |
| Break-glass alert sketch | `graph-payloads/break-glass-signin-alert.json` | F9 |
| Diagnostics → LAW | `diagnostics/entra-signins-to-law.bicep` | M11 |

Graph Bicep cannot declare PIM or Conditional Access yet; those stay as JSON
payloads until types exist.

## Offline validation (allowed anytime)

```bash
az bicep build --file infra/entra/platform-admin/main.bicep
az bicep build --file infra/entra/platform-admin/diagnostics/entra-signins-to-law.bicep
```

No Azure login required for `az bicep build`. Do **not** add a tenant
deployment or what-if step to CI for these files until S2-apply is approved.

## S2-apply checklist (after Gonzalo OK)

Record Gonzalo's OK via Agent Lead before any step below. Entra ID **P2**
cost (decision 1) and live ACR id (decision 5) are part of that OK.

1. Confirm `params/platform-admin.parameters.json` still has
   `allowTenantApply: false` in git; use a **local** override only for apply.
2. Deploy Graph Bicep (`main.bicep`) with a privileged identity that can
   create applications and groups — **not** from CI on every PR.
3. POST `graph-payloads/authentication-context.json`; write the **live ACR id**
   back to app config (`acr:platformadmin-stepup` placeholder) and an ADR note.
4. POST CA policy (start report-only); bind phishing-resistant MFA + ACR.
5. Configure PIM for Groups on the PlatformAdmin group: **eligible** members
   only; on activation require the PlatformAdmin ACR; no permanent active.
6. Apply token-lifetime policy; run the **F13 verification list** in
   `token-lifetime-policy.json` and record evidence in the apply notes.
7. Create break-glass account **manually** (no password in IaC). Register
   FIDO2; **Gonzalo holds the key**. Wire sign-in alert to **Gonzalo's email
   (configured in the alerting setup)** — never put the address in the repo.
8. Deploy `diagnostics/entra-signins-to-law.bicep` to the agreed LAW.
9. Update config keys: tenant id, admin audience / client id, live ACR id.
10. Security + DevOps sign-off; leave S1/S3 code gates unchanged.

## Quarterly access review (F10 / P2-1)

Every calendar quarter:

1. Export eligible + active PIM assignments for the PlatformAdmin group.
2. Confirm each eligible principal still needs catalog-steward access (F8).
3. Remove stale eligibility; never convert eligible → permanent active.
4. Confirm break-glass FIDO2 still held by Gonzalo and the alert channel still
   points at the configured alerting destination.
5. Spot-check sign-in logs for admin audience anomalies (M11).
6. File a short note under the #1093 epic (or successor) with date + reviewer.

## Break-glass (F9)

- Owner: **Gonzalo** (decision 2, 2026-10-31).
- Authenticator: **FIDO2** security key (Gonzalo holds it).
- Alerts: Gonzalo's email via the **alerting setup** — never commit the
  address.
- Excluded from the PlatformAdmin CA policy; still monitored via SignInLogs.

## Related

- S2-apply task: `ArggonManager/platform-admin/.../task-1093-s2-apply-entra.md`
- Email prep / SMTP staging gate (unrelated): #1100
