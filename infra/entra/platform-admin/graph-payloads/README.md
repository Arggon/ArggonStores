# Graph payloads not covered by Microsoft.Graph Bicep (or blocked at deploy)

Microsoft Graph Bicep v1.0 supports applications, groups, service principals,
users, app-role assignments, OAuth2 grants, and federated credentials. It does
**not** yet declare PIM for Groups, Conditional Access, authentication
contexts, or token-lifetime policies. It also **cannot deploy** role-assignable
groups (`isAssignableToRole: true`) — use the payload below at S2-apply.

These JSON documents are the **intended** Graph / ops bodies for **S2-apply**.
They are **not** applied by this PR. Applying them needs **Gonzalo's OK**.

| File | Purpose | ADR / review |
|---|---|---|
| `role-assignable-group.json` | Create role-assignable PlatformAdmin group + owners | F3, Security P2-2 |
| `assign-group-to-enterprise-app.json` | Assign group to enterprise app (ApplicationGroup emission) | Architect M1 / Reviewer L1 |
| `authentication-context.json` | CA authentication context (ACR) placeholder | F4 |
| `conditional-access-policy.json` | Phishing-resistant MFA → ACR + admin cloud app | F4/F5, Architect/Security P3 |
| `conditional-access-block-legacy.json` | Block legacy auth for PlatformAdmin | Security P2-1 |
| `pim-eligible-assignment.json` | PIM eligible member (not permanent active) | F3 |
| `token-lifetime-policy.json` | Access ≤ 15 min; **F13 no admin refresh** | F6, F13 |
| `federated-identity-credential.json` | Confidential client cred (FIC) — never client secret | Reviewer L3, Security P3 |
| `break-glass-signin-alert.json` | Break-glass sign-in alert sketch | F9 |

Authz model (complete): **ApplicationGroup** groups claim — see runbook §Authz model.
