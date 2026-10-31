# Graph payloads not covered by Microsoft.Graph Bicep

Microsoft Graph Bicep v1.0 supports applications, groups, service principals,
users, app-role assignments, OAuth2 grants, and federated credentials. It does
**not** yet declare PIM for Groups, Conditional Access policies, authentication
contexts, or token-lifetime policies
([msgraph-bicep-types#55](https://github.com/microsoftgraph/msgraph-bicep-types/issues/55),
[#87](https://github.com/microsoftgraph/msgraph-bicep-types/issues/87)).

These JSON documents are the **intended** Graph request bodies for **S2-apply**.
They are **not** applied by this PR. Applying them needs **Gonzalo's OK**
(Entra object create + Entra ID **P2** licence cost).

| File | Purpose | ADR lock |
|---|---|---|
| `authentication-context.json` | CA authentication context (ACR) placeholder | F4 |
| `conditional-access-policy.json` | Phishing-resistant MFA bound to that ACR | F4, F5 |
| `pim-eligible-assignment.json` | PIM eligible member on the PlatformAdmin group | F3 |
| `token-lifetime-policy.json` | Access token ≤ 15 min; **no admin refresh token** | F6, **F13** |
| `break-glass-signin-alert.json` | Scheduled query / alert sketch for break-glass sign-ins | F9 |

See [`docs/runbooks/platformadmin-entra.md`](../../../../docs/runbooks/platformadmin-entra.md).
