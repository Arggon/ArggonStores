# PlatformAdmin Entra (#1093 S2 / S2-apply)

Templates: [`infra/entra/platform-admin/`](../../infra/entra/platform-admin/).
Spec: [ADR-0010 PlatformAdmin amendment](../../ArggonManager/docs/adr/0010-catalog-product-ownership.md).
Plan: [design-729-slice-plan.md](../../ArggonManager/docs/design/design-729-slice-plan.md).

## Status

| Slice | State |
|---|---|
| **S2 — templates** | In progress on PR until Security + Architect + Reviewer sign-off on the head. |
| **S2-apply — tenant create** | **Blocked** on **Gonzalo's OK** (Entra object create + **Entra ID P2** licence cost). |
| **P2 licence / LAW retention cost** | Need **Gonzalo's OK** before buy or before raising LAW retention (cost impact). |

Do **not** run `az deployment`, `what-if` against the tenant, Graph `POST`, or
portal creates from the S2 templates PR or from CI.

## Authz model (ONE — groups claim via ApplicationGroup)

ADR-0010 **F3** + Architect **M1** / Reviewer **L1**: membership is an Entra
**security group claim** emitted only for groups **assigned to this admin app**.
This is the only authorization path.

| Piece | Value |
|---|---|
| Group | PlatformAdmin security group (role-assignable; PIM **eligible** only) |
| App | `groupMembershipClaims: **ApplicationGroup**`; optionalClaims emit `groups` (**object ids only**), plus F5 `auth_time` / `amr` / `acrs` on access + id tokens (Architect H2) |
| Enterprise-app assignment | At S2-apply, assign the PlatformAdmin group to this SP (`assign-group-to-enterprise-app.json`, zero-GUID `appRoleId`) so the OID is emitted |
| Service principal | `appRoleAssignmentRequired: **false**` (assignment is for claim emission only; not an app-role authz gate) |
| App role `PlatformAdmin` | **Removed** — do not create one; never authorize on `roles` |
| S1 API policy `PlatformAdmin` | Bound to the **admin scheme** (F18). Requires `groups` contains configured `PlatformAdmin:GroupId` (**object id**). **Never** `User.IsInRole`, never `UserRole`, never app-issued JWT |
| PIM timing | `groups` contains `GroupId` **only while PIM activation is active**. Eligible-but-not-activated ⇒ claim **absent** ⇒ policy fails closed |
| Overage | ApplicationGroup + single assigned group rules out JWT groups overage (`_claim_names` / `_claim_sources`). If those markers ever appear without a usable `groups` value, S1 **fails closed** |

After S2-apply (group assigned to the enterprise app), a **PIM-activated**
member receives a token with that group object id in `groups` and can pass the
S1 policy. Eligible-only (not activated) users do not get the claim.

### S1 config keys (Architect H2 — lock before S1)

| Config key | Meaning | Template source |
|---|---|---|
| `PlatformAdmin:Enabled` | Prod kill switch (F19); fail-closed until armed | S1 |
| `PlatformAdmin:TenantId` | Entra tenant id (`tid` pin, F12) | S2-apply record |
| `PlatformAdmin:Authority` | `https://login.microsoftonline.com/{tid}/v2.0` only — never `/common`, `/organizations`, `/consumers` | derived |
| `PlatformAdmin:Audience` | `api://arggonstores-platform-admin` (dedicated admin audience) | `identifierUri` |
| `PlatformAdmin:ClientId` | Admin app client id | app output |
| `PlatformAdmin:GroupId` | PlatformAdmin security group object id (`groups` claim value) | group create output |
| `PlatformAdmin:AuthenticationContext` | Live ACR id (placeholder until apply: `acr:platformadmin-stepup`) | ACR payload |

## F13 — there is no admin refresh token

**Binding:** PlatformAdmin issues **no long-lived refresh tokens**. Prefer
access-token-only (≤ 15 minutes, F6). App tag `F13-no-refresh-token`; empty
`requiredResourceAccess` (no `offline_access`); `isFallbackPublicClient: false`.

## Confidential client credentials (Reviewer L3 / Security P3)

S2-apply **MUST** use a **certificate** (`keyCredentials`) or a **federated
identity credential** (`graph-payloads/federated-identity-credential.json`).
**Never** create or store a client secret (`passwordCredentials`) in the repo,
in appsettings, or in Key Vault-less config.

## Deployer identity (Security P3)

Apply from a **PIM-elevated** or break-glass identity — **not** standing Global
Administrator and **not** CI. Typical least-privilege roles for apply:

- Application Administrator (app + FIC/certificate)
- Groups Administrator / Privileged Role Administrator (role-assignable group + owners)
- Conditional Access Administrator (CA + ACR)
- Privileged Role Administrator / Identity Governance Administrator (PIM for Groups)

## Offline validation (allowed anytime)

```bash
az bicep build --file infra/entra/platform-admin/main.bicep
az bicep build --file infra/entra/platform-admin/diagnostics/entra-signins-to-law.bicep
python3 infra/entra/platform-admin/scripts/validate-params.py \
  infra/entra/platform-admin/params/platform-admin.parameters.json
python3 infra/entra/platform-admin/scripts/validate-params.py \
  infra/entra/platform-admin/params/platform-admin.staging.parameters.example.json
```

`main.bicep` also asserts: if `deploymentTier` is `Staging` or `Production`,
`webRedirectUris` must not contain `localhost` or `127.0.0.1` (Security P2-3).

## What S2 templates cover

| Artifact | Path | Notes |
|---|---|---|
| Security group (intent) | `modules/admin-group.bicep` | `isAssignableToRole: true`; deploy via payload |
| Role-assignable group + owners | `graph-payloads/role-assignable-group.json` | Security P2-2; owners at apply time |
| Single-tenant admin app + SP | `modules/admin-app.bicep` | ApplicationGroup groups-claim authz |
| Assign group → enterprise app | `graph-payloads/assign-group-to-enterprise-app.json` | Architect M1 — claim emission |
| ACR placeholder | `graph-payloads/authentication-context.json` | F4 |
| CA MFA + admin app | `graph-payloads/conditional-access-policy.json` | F4/F5 + Security P3 |
| CA block legacy | `graph-payloads/conditional-access-block-legacy.json` | Security P2-1 |
| PIM eligible | `graph-payloads/pim-eligible-assignment.json` | F3; needs Entra ID P2 |
| Token lifetime / F13 | `graph-payloads/token-lifetime-policy.json` | F6/F13 |
| FIC (no client secret) | `graph-payloads/federated-identity-credential.json` | L3 |
| Break-glass alert | `graph-payloads/break-glass-signin-alert.json` | F9 |
| Diagnostics → LAW | `diagnostics/entra-signins-to-law.bicep` | M11; PIM via **AuditLogs** (Architect H1) |

## S2-apply checklist (after Gonzalo OK)

Record Gonzalo's OK via Agent Lead before any step. Entra ID **P2** cost
(decision 1), live ACR id (decision 5), and any **LAW retention ≥ 365 days**
cost impact need that OK.

1. Confirm git params keep `allowTenantApply: false`; use a **local** override only.
2. Run `validate-params.py` on the apply params file (fails if Staging/Production has localhost).
3. Create the **role-assignable** group via `role-assignable-group.json` with
   owners = Gonzalo + break-glass object ids (never commit the ids). Record
   `PlatformAdmin:GroupId`.
4. Deploy Graph Bicep app/SP (`main.bicep` app module) **or** equivalent Graph
   calls matching `admin-app.bicep` (`ApplicationGroup`, `appRoleAssignmentRequired: false`,
   optionalClaims `groups` + `auth_time` + `amr` + `acrs`).
5. **Assign** the PlatformAdmin group to the enterprise app via
   `graph-payloads/assign-group-to-enterprise-app.json` (required for
   `ApplicationGroup` to emit `PlatformAdmin:GroupId`). Keep
   `appRoleAssignmentRequired: false`.
6. Attach certificate or federated credential — **never** a client secret.
7. Staging/Production redirects: HTTPS only, **no localhost** (P2-3).
8. POST ACR; write live ACR id to `PlatformAdmin:AuthenticationContext`.
9. POST CA MFA policy (report-only) including admin app client id; POST block-legacy (report-only).
10. Configure PIM for Groups: **eligible** only; on activation require PlatformAdmin ACR.
11. Apply token-lifetime policy; run **F13 verification** list; empirically check access-token lifetime.
12. Break-glass: manual account + FIDO2 (Gonzalo holds key); alert to Gonzalo's email via alerting setup — never put the address in the repo.
13. Deploy diagnostics to LAW; set workspace retention **≥ 365 days** (M11 / Architect H3) — **cost needs Gonzalo OK**.
14. Update config keys table above; Security + DevOps sign-off.

## Rollback / tear-down (Reviewer L1)

Ordered undo after a bad apply (stop at the first step that was never done):

1. **Disable** both Conditional Access policies (MFA + block-legacy) — set
   `state: disabled` (do not delete until sign-in impact is reviewed).
2. **Remove PIM eligibility** schedule requests / assignments for the PlatformAdmin group.
3. **Remove** token-lifetime policy assignment from the admin application; delete the policy if unused elsewhere.
4. **Remove** federated credentials / certificates from the admin app (leave no orphaned secrets — there should be no client secret).
5. **Disable or delete** diagnostic settings for Entra → LAW (`entra-signins-to-law`).
6. **Disable** break-glass sign-in alert rule (scheduled query / action group link). Alert rules are often append-only in audit history — disable rather than destroy if compliance requires the trail.
7. **Delete** the admin service principal, then the application registration.
8. **Remove group owners** if needed, then **delete** the PlatformAdmin security group (only after membership is empty / PIM cleared). Role-assignable group delete may need Privileged Role Administrator.
9. **Revert** app config keys (`PlatformAdmin:*`) to unset / kill-switch off (`PlatformAdmin:Enabled=false`).
10. File a short note on #1093 with what was rolled back and why.

Do **not** leave a partially applied CA policy in `enabled` after rollback.

## Quarterly access review (F10 / P2-1)

Every calendar quarter: export PIM eligible/active for the group; remove stale
eligibility; never convert eligible → permanent active; confirm break-glass
FIDO2 still with Gonzalo and alert channel still from alerting setup; spot-check
SignInLogs / AuditLogs (PIM activations appear in **AuditLogs** — Architect H1).

### Sample KQL (PIM activation on PlatformAdmin group)

```kusto
AuditLogs
| where TimeGenerated > ago(90d)
| where OperationName has "Add member to role" or OperationName has "Add eligible member" or ActivityDisplayName has "PIM"
| where TargetResources has "{{PLATFORM_ADMIN_GROUP_ID}}"
| project TimeGenerated, OperationName, Result, Identity=Identity, InitiatedBy, TargetResources
```

## Break-glass (F9)

- Owner: **Gonzalo** (decision 2, 2026-10-31).
- Authenticator: **FIDO2** (Gonzalo holds the key).
- Alerts: Gonzalo's email via the **alerting setup** — never commit the address.
- Excluded from PlatformAdmin CA policies; still monitored via SignInLogs.

## Related

- S2-apply task: `ArggonManager/platform-admin/.../task-1093-s2-apply-entra.md`
- Email SMTP staging gate (unrelated): #1100

## F5 / H2 — step-up claims on admin access tokens (`auth_time`, `amr`, `acrs`)

`RequireRecentStepUp` (F5) **fail-closes** when `auth_time` is missing/unparseable,
or when neither an accepted MFA `amr` nor a matching `acrs` value is present.

`admin-app.bicep` registers optionalClaims on **accessToken** and **idToken**:

| Claim | In optionalClaims? | How it actually appears on the access token the API validates |
|---|---|---|
| `groups` | Yes (`essential: true`) | After PlatformAdmin group is assigned to the enterprise app (`ApplicationGroup`) |
| `auth_time` | Yes (`essential: false`) — Architect **H2** | Emitted once optionalClaims are applied; required for the 15-minute window. App-manifest `essential` is cosmetic (not OIDC fail-closed). |
| `amr` | Yes (`essential: false`) | Present for interactive user tokens after MFA; optionalClaims keeps it on v2 access tokens |
| `acrs` | Yes (`essential: false`) | **Only when** Conditional Access auth-context was satisfied **and** the client requested that context (claims challenge / MSAL `claims` / client capabilities). Registration alone does not mint `acrs`. |

**Security P3-1 — `acrs` value shape:** the access token carries the Graph authentication-context **`id`** (e.g. `c1` from `graph-payloads/authentication-context.json`), **not** the human placeholder/`displayName` string (`acr:platformadmin-stepup`). `PlatformAdmin:AuthenticationContext` must equal that live Graph **`id`** so RequireRecentStepUp's ACR match succeeds. MFA `amr` OR still covers step-up if the ACR pin is wrong.

### Manual steps that cannot be done in Bicep (S2-apply / admin client)

1. Create the live Authentication Context (ACR) via `graph-payloads/authentication-context.json`; write the live Graph **`id`** (e.g. `c1`) to `PlatformAdmin:AuthenticationContext` — never leave the human placeholder once Enabled (Security P3-1).
2. Enable the CA policy that references that ACR + the admin cloud app (`conditional-access-policy.json`).
3. Admin **client** must request the auth context when calling the PlatformAdmin API (claims challenge / MSAL) so Entra returns `acrs` on the access token. Pair the request with client capabilities **`xms_cc` / `cp1`** (Security P3-2 — MS documents `acrs` “often used along with” `xms_cc`) so the ACR path is operable end-to-end. Without that request, MFA `amr` alone can still satisfy F5 (OR), but ACR-only paths will not.
4. After apply, decode a live admin access token and confirm `auth_time`, `amr` (or `acrs` matching the Graph ACR **`id`**), and `groups` before setting `PlatformAdmin:Enabled=true`. Applying templates / arming Enabled needs explicit owner approval (S2-apply gate); do not run `az deployment` from this runbook alone.

Without `auth_time` (and without MFA/ACR), every admin call returns 401/403 even with a valid group.

