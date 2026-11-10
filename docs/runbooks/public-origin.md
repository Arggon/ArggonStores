# Public origin: serving the storefront on arggonstores.com

Prod's storefront/POS SPA is Azure Static Web Apps `arggonstores-pos` (default host
`lively-rock-0b3899b0f.7.azurestaticapps.net`); the API is Container App `api`. This runbook
covers moving the public origin to `https://arggonstores.com` without breaking CORS.

## Step 1: PUBLIC_ORIGIN (deploy-prod.sh + AppHost)

| Input | Where | Effect |
|---|---|---|
| `PUBLIC_ORIGIN` (optional, non-secret, e.g. `https://arggonstores.com`) | variable group `arggonstores-prod` (ADO maps non-secret group variables to env vars automatically) | becomes `POS_ORIGIN` → `Parameters__pos_origin` |
| `Parameters__cors-additional-origins` | set by deploy-prod.sh, never by hand | the SWA default origin, kept allowed during the transition |

`pos-origin` feeds, in the AppHost: `Cors__AllowedOrigins__0`, `PosSettings__StorefrontBaseUrl`
(MercadoPago `back_urls`) and `MercadoPagoApplication__OAuthSuccessRedirectUri` /
`OAuthFailureRedirectUri` (`<origin>/inventory/store-settings`). Each extra origin becomes
`Cors__AllowedOrigins__1..N`; the API's CORS policy, the MP OAuth start Origin/Referer gate and
the preapproval origin check all read the whole `Cors:AllowedOrigins` array.

**Unset `PUBLIC_ORIGIN` = unchanged behavior:** pos-origin stays the SWA default origin, no
extra CORS origin is passed, and the published `api` template is identical to before.

Validation: `PUBLIC_ORIGIN` must be `https://host[:port]` (no path, query, user info or
trailing slash; it is lowercased); anything else fails the deploy before migrations run. The
AppHost rejects an invalid `cors-additional-origins` entry before publishing.

Deploy smoke: the CORS preflight runs from every allowed origin; the storefront checks
(appsettings, root, blazor.js, /login) always use the SWA default host, so they don't depend on
custom-domain DNS.

### Order (CORS never breaks)
1. Merge and deploy with `PUBLIC_ORIGIN` set **before** the apex DNS goes live: the API then
   accepts both `https://arggonstores.com` and the SWA origin. MP return pages point to the apex
   from this deploy on, so the apex must be serving within the same window (or set
   `PUBLIC_ORIGIN` only once the SWA custom domain shows Ready).
2. Add the SWA custom domain + DNS, wait for Ready (cert issued).
3. Keep the SWA origin allowed until the apex has been stable for 1–2 weeks.

Rollback: remove `PUBLIC_ORIGIN` from the variable group and redeploy (or reactivate the
previous `api` revision); the SWA default host never stops working.

Checks: tests in `scripts/tests/apply-migrations.test.sh` (script side),
`tests/ArggonStores.E2E.Tests/AppHostPublishCorsOriginsTests.cs` (published bicep) and
`MercadoPagoOAuthStateTests` (two allowed origins at runtime).
