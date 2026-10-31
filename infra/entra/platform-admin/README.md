# PlatformAdmin Entra IaC (#1093 S2)

Checked-in **templates and runbook only**. This directory does **not** create
anything in the Entra tenant.

| | |
|---|---|
| Spec | [ADR-0010 PlatformAdmin amendment](../../../ArggonManager/docs/adr/0010-catalog-product-ownership.md) (F1–F13) |
| Plan | [design-729-slice-plan.md](../../../ArggonManager/docs/design/design-729-slice-plan.md) § S2 |
| Task | [task-1093-s2-entra-templates](../../../ArggonManager/platform-admin/epic-platformadmin-stepup/story-platformadmin-foundation/task-1093-s2-entra-templates.md) |
| Apply task | [task-1093-s2-apply-entra](../../../ArggonManager/platform-admin/epic-platformadmin-stepup/story-platformadmin-foundation/task-1093-s2-apply-entra.md) (**Gonzalo OK**) |
| Runbook | [`docs/runbooks/platformadmin-entra.md`](../../../docs/runbooks/platformadmin-entra.md) |

## What is in Graph Bicep

| File | Resource |
|---|---|
| `modules/admin-group.bicep` | Entra security group (F3) |
| `modules/admin-app.bicep` | Single-tenant app + service principal (F1, F12) |
| `main.bicep` | Composes the modules; `allowTenantApply` defaults **false** |
| `params/platform-admin.parameters.json` | Placeholders only |

Offline validate (no deployment, no what-if against the tenant):

```bash
az bicep build --file infra/entra/platform-admin/main.bicep
az bicep build --file infra/entra/platform-admin/diagnostics/entra-signins-to-law.bicep
```

## What is NOT in Graph Bicep yet

See [`graph-payloads/`](graph-payloads/) for intended Graph bodies:

- PIM eligible assignment (F3) — needs **Entra ID P2**
- Conditional Access + authentication context ACR placeholder (F4 / F5)
- Token lifetime policy (F6) and **F13 no admin refresh token** verification list
- Break-glass account (manual FIDO2; Gonzalo holds the key) + sign-in alert (F9)
- Quarterly access-review procedure (F10) — in the runbook

Diagnostics → Log Analytics (M11): [`diagnostics/entra-signins-to-law.bicep`](diagnostics/entra-signins-to-law.bicep).

## F13 — no admin refresh token

**PlatformAdmin issues no long-lived refresh token.** Prefer access-token-only
(≤ 15 minutes, F6). The app module tags the registration `F13-no-refresh-token`,
keeps `requiredResourceAccess` empty (no `offline_access`), and sets
`isFallbackPublicClient: false`. S2-apply **must** verify this claim before
arming Staging/Production admin auth.

## Gates (do not skip)

1. **This PR / S2 templates:** merge docs + Bicep only. No `az deployment`, no
   Graph POST, no portal create, no licence purchase.
2. **S2-apply** and **Entra ID P2** licence cost: need **Gonzalo's OK** via
   Agent Lead (ADR-0010 decisions 1 and 5). Record live ACR id + tenant id
   back into config / ADR note after apply.
