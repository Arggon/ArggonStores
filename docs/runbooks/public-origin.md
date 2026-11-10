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

- **Security ruling:** `js/canonical-host.js` is a static same-origin file (CSP `script-src
  'self'`, no inline, no new host). It hard-codes both the single SWA default host
  `lively-rock-0b3899b0f.7.azurestaticapps.net` (exact equality with `location.hostname`) and
  the target `https://arggonstores.com`, and appends only `pathname + search + hash`. It does
  nothing else. It is in the payment-page script inventory with a PCI DSS 6.4.3 justification.
- `wwwroot/index.html` ships `<meta name="arggon-canonical-redirect" content="" />` (empty =
  off) and loads the script synchronously, first in `<head>`, before Blazor boots. The meta is
  **only an on/off switch**: any value is ignored except as "on", and it is never a URL.
- deploy-prod.sh, with `PUBLIC_ORIGIN` set:
  - **Before** the apex gate and migrations: `set-canonical-origin.sh --check` fails the deploy
    unless `PUBLIC_ORIGIN` and the SWA default host equal the script's constants. Moving to
    another domain is a code change with Security review.
  - After publishing: it sets the switch to `on`, fails unless the empty switch is there exactly
    once, and deletes `index.html.br/.gz` (stale pre-compressed copies).
- localhost, the apex and SWA preview environments (`lively-rock-0b3899b0f-<n>...`,
  `<name>-<env>.<region>...`) never match the hard-coded host, so they never redirect.
  `staticwebapp.config.json` can't do this (SWA routes can't match on host).
- Deploy smoke: the SWA host serves the switch `on` and the apex serves the SPA.

**Pre-deploy gate (fails closed).** With `PUBLIC_ORIGIN` set, deploy-prod.sh first requires
`$PUBLIC_ORIGIN/` (already a full `https://` origin) to answer **200 over a certificate curl verifies** with the SPA root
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

The API re-validates `Cors:AllowedOrigins` at startup (`CorsOriginOptionsValidator`,
ValidateOnStart, production-like environments): an entry that isn't exactly
`https://host[:port]` aborts startup with the offending index, so a malformed origin can't
silently break CORS, the OAuth start gate or the preapproval allowlist.

Validation: `PUBLIC_ORIGIN` must be `https://host[:port]` (no path, query, user info or
trailing slash; it is lowercased); anything else fails the deploy before migrations run. The
AppHost rejects an invalid `cors-additional-origins` entry before publishing.

Deploy smoke: the CORS preflight runs from every allowed origin and requires an exact
`Access-Control-Allow-Origin` echo of that origin (not `*`, not another allowed origin); the storefront checks
(appsettings, root, blazor.js, /login) always use the SWA default host, so they don't depend on
custom-domain DNS.

### Order (CORS never breaks for real users)
1. Merge this change: with `PUBLIC_ORIGIN` unset nothing changes.
2. Add the SWA custom domain `arggonstores.com` + DNS and wait for **Ready** (cert issued).
   The apex now serves the SPA but its API calls are still CORS-blocked; it isn't announced
   yet, and the SWA URL keeps working fully.
3. **Gate before the deploy (manual + automatic):** `https://arggonstores.com/` answers 200 in a
   browser with a valid certificate (no warning). The deploy re-checks this and fails closed.
4. **Cutover window (PM):** run the cutover deploy in a low-traffic window: an **early weekday
   morning, 07:30–09:00 ART**. That's inside the prod deploy window (weekdays 07:30–22:30 ART)
   and after prod Postgres's nightly stop (00:07–07:13 ART) has ended; confirm the database is up
   before starting. Never start in the Postgres stop window or late evening: the one-time
   re-login and any rollback need people awake and the DB running.
   Set `PUBLIC_ORIGIN=https://arggonstores.com` and deploy (manual master run). This one deploy
   ships the API origins (both allowed), MP returns / OAuth return on the apex AND the SWA-host
   redirect. Don't set `PUBLIC_ORIGIN` before step 2 is Ready.
5. Smoke from the apex (login, catalog, a checkout) and from the SWA host (it must land on the
   apex with the same path), then announce, including the one-time re-login.
6. Keep the SWA origin allowed in CORS until the apex has been stable for 1–2 weeks (requests
   already in flight, MP returns on old preferences).
7. **After go-live cleanup (PM tracks it):** remove the legacy SWA default origin from CORS
   (deploy-prod.sh stops passing it as `cors-additional-origins`), and drop
   `https://*.azurecontainerapps.io` from the CSP `connect-src` once the SPA uses
   `api.arggonstores.com` (step 2). Both are transition-only allowances.

Rollback: remove `PUBLIC_ORIGIN` from the variable group and redeploy (or reactivate the
previous `api` revision and redeploy the SPA); the SWA default host never stops serving, and an
SPA deploy without `PUBLIC_ORIGIN` ships the empty switch (redirect off). Sessions made on the apex
are lost again on the way back.

Checks: tests in `scripts/tests/apply-migrations.test.sh` (script side, apex gate,
`set-canonical-origin.sh`, and `canonical-host.js` behavior via node when installed),
`tests/ArggonStores.Web.Tests/IndexHtmlCanonicalHostTest.cs` (placeholder off by default, script
first and synchronous),
`tests/ArggonStores.E2E.Tests/AppHostPublishCorsOriginsTests.cs` (published bicep) and
`MercadoPagoOAuthStateTests` (two allowed origins at runtime).
