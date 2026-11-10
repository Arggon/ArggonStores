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

### Order (CORS never breaks for real users)
1. Merge this change: with `PUBLIC_ORIGIN` unset nothing changes.
2. Add the SWA custom domain `arggonstores.com` + DNS and wait for **Ready** (cert issued).
   The apex now serves the SPA but its API calls are still CORS-blocked; it isn't announced
   yet, and the SWA URL keeps working fully.
3. Set `PUBLIC_ORIGIN=https://arggonstores.com` and deploy (manual master run). From this
   revision the API allows both origins, and MP return pages / OAuth return go to the apex,
   which already serves (step 2). Don't set `PUBLIC_ORIGIN` before step 2 is Ready, or MP
   buyers would be sent back to a host that doesn't resolve yet. If `api.arggonstores.com` is
   already bound in the portal, this deploy **removes** that binding unless step 2's variables
   are set in the same deploy (see the binding-loss rule below).
4. Smoke from the apex (login, catalog, a checkout), then announce.
5. Keep the SWA origin allowed until the apex has been stable for 1–2 weeks.

Rollback: remove `PUBLIC_ORIGIN` from the variable group and redeploy (or reactivate the
previous `api` revision); the SWA default host never stops working.

## Step 2: api.arggonstores.com (API custom domain)

| Input (variable group `arggonstores-prod`, non-secret) | Effect when **both** are set |
|---|---|
| `API_CUSTOM_DOMAIN` (e.g. `api.arggonstores.com`) | AppHost `Parameters:api-custom-domain`; `ConfigureCustomDomain` declares it on Container App `api`, so every `aspire deploy` keeps the binding |
| `API_CUSTOM_DOMAIN_CERTIFICATE` (managed cert resource name shown in the portal) | AppHost `Parameters:api-custom-domain-certificate`; the binding is `SniEnabled` with that managed certificate |

Also derived from `https://<API_CUSTOM_DOMAIN>`: the SPA `ApiBaseUrl`
(`appsettings.Production.json`), `ARGGONSTORES_API_BASE_URL` (MP webhook `notification_url`
of new payments) and the default `MERCADOPAGO_REDIRECT_URI` (only when that variable is empty;
an explicit value still wins, with a warning if it is on another host, because the OAuth
`__Host-` nonce cookie is set on the host the SPA starts the flow on).

**Off by default (both unset = no custom domain in the Bicep).** Setting only one fails the
deploy before migrations. Declaring the domain makes ACA validate the DNS records and the
certificate at deploy time, so set the variables only after the portal shows the domain
**Secured**.

> **Binding-loss rule (Architect H1).** With `API_CUSTOM_DOMAIN`/`API_CUSTOM_DOMAIN_CERTIFICATE`
> unset, `aspire deploy` generates Bicep with **no `customDomains`** and **removes** the
> `api.arggonstores.com` binding, including one made in the portal. Aspire does not create the
> certificate: `API_CUSTOM_DOMAIN_CERTIFICATE` names the **existing** portal managed certificate
> (resource name as shown in the Container Apps environment's *Certificates* blade, *Managed
> certificate* tab).
> - Once the portal shows the domain **Secured**, **no prod deploy** until both variables are
>   set in variable group `arggonstores-prod`.
> - Any Aspire upgrade must keep `ConfigureCustomDomain` (the AppHost publish test
>   `AppHostPublishApiCustomDomainTests` fails if the `customDomains` block disappears).
> - Turning the flag off is a deliberate rollback: move the MP webhook and OAuth redirect URLs
>   back to the old host **first**.
> - Prod deploys are manual-only runs on master (`azure-pipelines.yml` deploy stage), so merges
>   to dev/master never drop the binding. But the **step-1 (#1267) prod deploy will drop it**
>   unless step 2 ships in the **same** deploy with both variables set, or the binding is
>   re-added in the portal afterwards.

Order:
1. DNS (DNS only / grey): TXT `asuid.api` = the environment's custom domain verification ID,
   CNAME `api` → the Container App FQDN.
2. Portal: Container App `api` → Custom domains → Add → Managed certificate → `api.arggonstores.com`.
   Wait for Secured; copy the certificate name (Container Apps environment → Certificates →
   Managed certificate).
3. MP developer panel: add `https://api.arggonstores.com/api/stores/settings/mercadopago/oauth/callback`
   as a redirect URL (keep the old one while both exist).
4. Set both variables (clear or update `MERCADOPAGO_REDIRECT_URI`) and deploy, with step 1 and
   step 2 in the same release if step 1 hasn't been deployed yet. Smoke runs on the Container
   App FQDN **and** the custom domain (health, HSTS, unsigned webhook rejected, OAuth callback).
5. Last: switch the MP panel webhook URL to `https://api.arggonstores.com/api/webhooks/mercadopago`.

The Container App FQDN keeps serving (ingress unchanged); webhook handling doesn't depend on
the Host header, so notifications for payments created before the switch still arrive on the
old host. CSP `connect-src` allows both `https://api.arggonstores.com` and
`https://*.azurecontainerapps.io` (drop the wildcard after the transition).
`SubdomainMiddleware` never treats `api.*` as a store.

**Managed certificate renewal (Architect H3).** ACA renews managed certificates automatically
(HTTP/CNAME validation against the app). `api` runs with `MinReplicas = 0`; watch the **first
renewal** (about 6 months after issuance; portal → environment → Certificates shows the expiry)
and confirm it succeeds while the app is scaled to zero. Fallback if renewal fails: set
`MinReplicas = 1` on `api` in the AppHost (small always-on cost) and redeploy.

Rollback: move the MP webhook/OAuth URLs back to the old host, then clear both variables and
redeploy. The SPA goes back to the FQDN and that deploy removes the binding (ACA keeps the
managed certificate resource).

Checks: tests in `scripts/tests/apply-migrations.test.sh` (script side),
`tests/ArggonStores.E2E.Tests/AppHostPublishCorsOriginsTests.cs` (published bicep) and
`MercadoPagoOAuthStateTests` (two allowed origins at runtime); step 2:
`AppHostPublishApiCustomDomainTests`, `SubdomainMiddlewareTests`, the CSP test in
`PaymentPageScriptIntegrityTests` and the API_CUSTOM_DOMAIN cases in the apply-migrations harness.
