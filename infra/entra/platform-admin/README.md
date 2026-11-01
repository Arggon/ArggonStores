# PlatformAdmin Entra IaC (#1093 S2)

Checked-in **templates and runbook only**. Does **not** create anything in the Entra tenant.

| | |
|---|---|
| Spec | [ADR-0010](../../../ArggonManager/docs/adr/0010-catalog-product-ownership.md) (F1–F13) |
| Plan | [design-729-slice-plan.md](../../../ArggonManager/docs/design/design-729-slice-plan.md) § S2 |
| Runbook | [`docs/runbooks/platformadmin-entra.md`](../../../docs/runbooks/platformadmin-entra.md) |

## Authz model (complete — ApplicationGroup claim)

ADR-0010 **F3** / Architect **M1**: membership = Entra **security group claim**
for groups **assigned to this app only**.

- App: `groupMembershipClaims: ApplicationGroup` + optionalClaims `groups` + F5 `auth_time`/`amr`/`acrs` (Architect H2)
- S2-apply: assign PlatformAdmin group to the enterprise app (`assign-group-to-enterprise-app.json`)
- SP: `appRoleAssignmentRequired: false` (claim emission only)
- No `PlatformAdmin` app role
- S1 policy: admin scheme + `groups` ∋ `PlatformAdmin:GroupId` **only while PIM is active**

## Offline validate

```bash
az bicep build --file infra/entra/platform-admin/main.bicep
az bicep build --file infra/entra/platform-admin/diagnostics/entra-signins-to-law.bicep
python3 infra/entra/platform-admin/scripts/validate-params.py \
  infra/entra/platform-admin/params/platform-admin.parameters.json
python3 infra/entra/platform-admin/scripts/validate-params.py \
  infra/entra/platform-admin/params/platform-admin.staging.parameters.example.json
```

Staging/Production params with localhost fail the assert / script (Security P2-3).

## Gates

1. This PR: templates only — no deploy / what-if / Graph create.
2. **S2-apply**, **Entra ID P2**, and **LAW ≥ 365d retention cost** need **Gonzalo's OK**.
3. Confidential client: **certificate or federated credential only** — never a client secret.
