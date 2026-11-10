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
extra CORS origin is passed, the published `api` template is identical to before (verified by
diffing a local `aspire publish` of `dev` and this branch), no apex gate runs and the SPA's
canonical-host meta stays empty (redirect off).

Not changed by `PUBLIC_ORIGIN`: the MercadoPago OAuth **callback** (`MERCADOPAGO_REDIRECT_URI`,
an API URL). An explicit value is passed through untouched; empty keeps the API-FQDN default
(harness-tested). Moving the callback to `api.arggonstores.com` is step 2.

### Canonical host redirect (SWA default host → public origin)
Browser storage is per origin, so two live hosts would split sessions, carts and guest order
tokens. With `PUBLIC_ORIGIN` set, the same deploy turns on a client-side redirect:

- `wwwroot/index.html` ships `<meta name="arggon-canonical-origin" content="" data-redirect-from="" />`
  (empty = off) and loads `js/canonical-host.js` synchronously, first in `<head>`, before
  Blazor boots (an external file because the CSP has no `'unsafe-inline'`).
- deploy-prod.sh runs `scripts/deploy/set-canonical-origin.sh` on the published wwwroot: it
  fills the meta with `PUBLIC_ORIGIN` and the exact SWA default host, fails unless the empty
  placeholder is there exactly once, and deletes `index.html.br/.gz` (stale pre-compressed copies).
  The value is in the HTML itself: no fetch, no race.
- The script calls `location.replace(PUBLIC_ORIGIN + path + query + hash)` only when
  `location.hostname` equals that exact host. localhost, the apex itself and SWA preview
  environments (`lively-rock-0b3899b0f-<n>.7.azurestaticapps.net`, `<name>-<env>.<region>...`)
  never match, so they never redirect. `staticwebapp.config.json` can't do this (SWA routes
  can't match on host).
- Deploy smoke: the SWA host serves the filled meta and the apex serves the SPA.

**Pre-deploy gate (fails closed).** With `PUBLIC_ORIGIN` set, deploy-prod.sh first requires
`https://$PUBLIC_ORIGIN/` to answer **200 over a certificate curl verifies** with the SPA root
(`<div id="app">`), before migrations or anything else (also in `DRY_RUN`). Otherwise the deploy
stops: redirecting the SWA host, MP returns and OAuth returns to a host without a valid cert
would strand users.

**One-time effect of the switch (announce it):** everything the SPA keeps in the SWA origin's
`localStorage` stays behind on the old host:
- staff/POS sessions and customer-account sessions: everyone logs in again once on the apex;
- carts in progress;
- guest order tokens (`order_token_<orderId>`). A buyer whose MercadoPago return lands after the
  switch (their preference still has the SWA `back_url`; the redirect keeps path + query) gets
  the neutral **"No encontramos este pedido"** view (`StorefrontOrderNotFound`, from
  `Storefront.razor.cs` when no saved token resolves the order) with links to the store and to
  **Mis pedidos** (`/account/orders`, needs a customer login). The payment itself is not
  affected: the MP webhook updates the order server-side and the seller sees it as usual. A pure
  guest has no self-service view of that order afterwards; the seller confirms it.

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
3. **Gate before the deploy (manual + automatic):** `https://arggonstores.com/` answers 200 in a
   browser with a valid certificate (no warning). The deploy re-checks this and fails closed.
4. Set `PUBLIC_ORIGIN=https://arggonstores.com` and deploy (manual master run). This one deploy
   ships the API origins (both allowed), MP returns / OAuth return on the apex AND the SWA-host
   redirect. Don't set `PUBLIC_ORIGIN` before step 2 is Ready. If `api.arggonstores.com` is
   already bound in the portal, this deploy **removes** that binding unless step 2's variables
   are set in the same deploy (see the binding-loss rule below; the deploy now refuses this).
5. Smoke from the apex (login, catalog, a checkout) and from the SWA host (it must land on the
   apex with the same path), then announce, including the one-time re-login.
6. Keep the SWA origin allowed in CORS until the apex has been stable for 1–2 weeks (requests
   already in flight, MP returns on old preferences).

Rollback: remove `PUBLIC_ORIGIN` from the variable group and redeploy (or reactivate the
previous `api` revision and redeploy the SPA); the SWA default host never stops serving, and an
SPA deploy without `PUBLIC_ORIGIN` ships the empty meta (redirect off). Sessions made on the apex
are lost again on the way back.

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

Checks: tests in `scripts/tests/apply-migrations.test.sh` (script side, apex gate,
`set-canonical-origin.sh`, and `canonical-host.js` behavior via node when installed),
`tests/ArggonStores.Web.Tests/IndexHtmlCanonicalHostTest.cs` (placeholder off by default, script
first and synchronous),
`tests/ArggonStores.E2E.Tests/AppHostPublishCorsOriginsTests.cs` (published bicep) and
`MercadoPagoOAuthStateTests` (two allowed origins at runtime); step 2:
`AppHostPublishApiCustomDomainTests`, `SubdomainMiddlewareTests`, the CSP test in
`PaymentPageScriptIntegrityTests` and the API_CUSTOM_DOMAIN cases in the apply-migrations harness.
