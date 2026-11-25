# Public origin: serving the storefront on arggonstores.com

Prod's storefront/POS SPA is Azure Static Web Apps `arggonstores-pos` (default host
`lively-rock-0b3899b0f.7.azurestaticapps.net`); the API is Container App `api`. This runbook
covers moving the public origin to `https://arggonstores.com` without breaking CORS.

## Current state — production (2026-11-13)

| Area | State |
|---|---|
| **Step 2 — `api.arggonstores.com`** (API custom domain) | **DONE.** Bound with its managed certificate; the SPA `ApiBaseUrl`, the `notification_url` of new payments and the default OAuth callback use `https://api.arggonstores.com`. Shipped by the Azure DevOps cutover run **1575**. Managed certificate expires **2027-05-10** (portal → environment → Certificates; re-read before planning the renewal watch, see *Managed certificate renewal* under Step 2). |
| **Step 1 — apex `PUBLIC_ORIGIN` cutover** | **DONE (2026-11-12).** `PUBLIC_ORIGIN=https://arggonstores.com` is set in `arggonstores-prod`; the canonical meta is **on** on both hosts (the SWA default host redirects to the apex, client-side); the API echoes `Access-Control-Allow-Origin: https://arggonstores.com`; the live revision (`api--0000032`) shows `Cors__AllowedOrigins__0`=apex / `__1`=SWA host, `PosSettings__StorefrontBaseUrl`=apex and the MP OAuth return page on the apex. Only the one-time re-login **announcement** remains a human comms step. |
| **Transition allowances** | **ACTIVE by design — must be removed after the stability windows.** The SWA default origin stays allowed in CORS (`Parameters__cors-additional-origins`, clock from 2026-11-12, earliest removal 2026-11-26) and `https://*.azurecontainerapps.io` stays in the CSP `connect-src` (SPA on `api.*` since 2026-11-11, 2-week mark 2026-11-25). Board leaves: `task-cors-remove-legacy-swa-origin`, `task-csp-drop-azurecontainerapps-wildcard`. Keep the MP Card Brick CSP origins added on 2026-11-12. |
| **MercadoPago panel webhook URL** | **VERIFIED (2026-11-13).** Panel production URL is `https://api.arggonstores.com/api/webhooks/mercadopago` (user-confirmed 2026-11-12); a real delivery for payment `189431106302` was signature-accepted and stored at 2026-11-13 15:53Z (`Stored MercadoPago webhook event …`), and unsigned POSTs still get `503` as expected. |
| **`www.arggonstores.com` and `http://`** | Live **301** redirects to the apex at the edge (Cloudflare; path + query preserved). |
| **SWA default host → apex** | **ON since the 2026-11-12 cutover.** A **client-side redirect** (`js/canonical-host.js`) with the deploy-set meta `on` — **not an HTTP 301**; it turns off only if a deploy publishes the empty switch. |

### Execution log

| Step | State | Evidence |
|---|---|---|
| Step 2 — `api.arggonstores.com` | **DONE** (2026-11-11) | Binding + managed cert live; SPA `ApiBaseUrl = https://api.arggonstores.com/`; ADO cutover run **1575** (`api--0000024` at 100%, SPA published, previous revision retired) — [`docs/remaining-work-2026-11-05.md`](../remaining-work-2026-11-05.md):548,551,582 |
| Step 1 — apex `PUBLIC_ORIGIN` cutover | **DONE** (2026-11-12) | ADO manual master deploy **1619** (master `b42214c9`) succeeded; live `api--0000032` (2026-11-13) has the apex in CORS, the canonical meta is `on`, the apex storefront renders and `/health/ready` is 200. One-time re-login announcement is the remaining human step. |
| MercadoPago panel webhook | **VERIFIED** (2026-11-13) | Real delivery `189431106302` signature-accepted and stored (API log 2026-11-13 15:53Z); unsigned POST rejected (503). |
| SEO/PWA assets (N2) | **DONE + LIVE** (2026-11-13) | Hotfix PR #1334 (master `5aae0254`) → carried into master `29936182a`; live `robots.txt`=`text/plain`, `sitemap.xml`=`text/xml`, `icon-512.png`/`og-image.png`=`image/png`, `lang=es-AR` + canonical/OG. |
| Transition allowances | **ACTIVE** | SWA origin in CORS (cleanup after 2026-11-26); `https://*.azurecontainerapps.io` in CSP `connect-src` (drop after 2026-11-25). |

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
1. **[DONE]** Merge this change: with `PUBLIC_ORIGIN` unset nothing changes.
2. **[DONE]** Add the SWA custom domain `arggonstores.com` + DNS and wait for **Ready** (cert issued).
   The apex now serves the SPA but its API calls are still CORS-blocked; it isn't announced
   yet, and the SWA URL keeps working fully.
3. **[DONE]** **Gate before the deploy (manual + automatic):** `https://arggonstores.com/` answers 200 in a
   browser with a valid certificate (no warning). The deploy re-checks this and fails closed.
4. **[DONE 2026-11-12 — ADO 1619]** **Cutover window (PM):** run the cutover deploy in a low-traffic window: an **early weekday
   morning, 07:30–09:00 ART**. That's inside the prod deploy window (weekdays 07:30–22:30 ART)
   and after prod Postgres's nightly stop (00:07–07:13 ART) has ended; confirm the database is up
   before starting. Never start in the Postgres stop window or late evening: the one-time
   re-login and any rollback need people awake and the DB running.
   Set `PUBLIC_ORIGIN=https://arggonstores.com` and deploy (manual master run). This one deploy
   ships the API origins (both allowed), MP returns / OAuth return on the apex AND the SWA-host
   redirect. Don't set `PUBLIC_ORIGIN` before step 2 is Ready. If `api.arggonstores.com` is
   already bound in the portal, this deploy **removes** that binding unless step 2's variables
   are set in the same deploy (see the binding-loss rule below; the deploy now refuses this).
5. **[DONE 2026-11-13 — technical smoke verified; announcement pending]** Smoke from the apex (login, catalog, a checkout) and from the SWA host (it must land on the
   apex with the same path), then announce, including the one-time re-login.
6. **[DONE — clock started 2026-11-12; keep until 2026-11-26]** Keep the SWA origin allowed in CORS until the apex has been stable for 1–2 weeks (requests
   already in flight, MP returns on old preferences).
7. **[PENDING — cleanups, earliest 2026-11-25/26]** **After go-live cleanup (PM tracks it):** remove the legacy SWA default origin from CORS
   (deploy-prod.sh stops passing it as `cors-additional-origins`), and drop
   `https://*.azurecontainerapps.io` from the CSP `connect-src` once the SPA uses
   `api.arggonstores.com` (step 2). Both are transition-only allowances. Board leaf for the
   CSP part: `task-csp-drop-azurecontainerapps-wildcard`. The keep-binding rollback (Step 2) needs
   the FQDN back in `connect-src` first.

Rollback: remove `PUBLIC_ORIGIN` from the variable group and redeploy (or reactivate the
previous `api` revision and redeploy the SPA); the SWA default host never stops serving, and an
SPA deploy without `PUBLIC_ORIGIN` ships the empty switch (redirect off). Sessions made on the apex
are lost again on the way back.

## Step 2: api.arggonstores.com (API custom domain)

| Input (variable group `arggonstores-prod`, non-secret) | Effect when **both** are set |
|---|---|
| `API_CUSTOM_DOMAIN` (e.g. `api.arggonstores.com`) | AppHost `Parameters:api-custom-domain`; `ConfigureCustomDomain` declares it on Container App `api`, so every `aspire deploy` keeps the binding |
| `API_CUSTOM_DOMAIN_CERTIFICATE` (managed cert resource name shown in the portal) | AppHost `Parameters:api-custom-domain-certificate`; the binding is `SniEnabled` with that managed certificate |
| `API_PUBLIC_HOST` (optional; unset in normal operation) | Rollback only ("keep binding" mode): set to the Container App FQDN while both variables above stay set. The binding stays, but the public API base goes back to the FQDN. Any other value fails the deploy. |
| `API_CUSTOM_DOMAIN_REMOVE` (optional; `yes` only) | Acknowledges that this deploy removes a bound custom domain (the guard below stops the deploy otherwise). Only after the Rollback removal gate |
| `API_CUSTOM_DOMAIN_GUARD_OVERRIDE` (break-glass; `yes` only; **never in the variable group**; needs Gonzalo's explicit OK) | Lets a prod deploy continue when the binding guard's az lookup errors; logged as a pipeline warning. Never bypasses a confirmed drop |

Also derived from `https://<API_CUSTOM_DOMAIN>`: the SPA `ApiBaseUrl`
(`appsettings.Production.json`), `ARGGONSTORES_API_BASE_URL` (MP webhook `notification_url`
of new payments) and the default `MERCADOPAGO_REDIRECT_URI` (only when that variable is empty;
an explicit value still wins, but it must be on the public API host, because the OAuth
`__Host-` nonce cookie is set on the host the SPA starts the flow on. A mismatch **fails a prod
deploy** before migrations (Security ruling 2); dev/local runs only warn).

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
> - Turning the flag off is a deliberate rollback that follows the **Rollback** section below
>   (keep-binding first, settle, then remove). Never just clear the variables.
> - **Enforced (Reviewer L8):** before migrations, deploy-prod.sh runs a read-only
>   `az containerapp hostname list -g <rg> -n api` and **stops** if a bound domain isn't the
>   one this deploy declares, unless `API_CUSTOM_DOMAIN_REMOVE=yes`. It also runs in DRY_RUN.
> - **Prod is the default (fail closed; Security #1272).** Only an explicit `DEPLOY_ENV=dev` or
>   `DEPLOY_ENV=local` (exact, lowercase) runs in warnings mode, and only when `TF_BUILD` is
>   unset and the resource group isn't `ArggonStoresProd` (any case). Everything else is prod:
>   - `DEPLOY_ENV` unset, empty, unknown or typo'd;
>   - any Azure Pipelines run;
>   - an RG typo, since there is no dev resource group, so the RG can only force prod.
>
>   The log line `Deploy strictness: ...: <reason>` shows the resolved mode and why. It names
>   only `dev`, `local`, `unset` or `other`, never the raw `DEPLOY_ENV` value, so a value can't inject
>   a `##vso[...]` logging command. The prod
>   pipeline doesn't set `DEPLOY_ENV`; set `DEPLOY_ENV=local` only for a local or harness run
>   (the harness does).
> - **Lookup errors fail closed in prod (Architect M2, Security ruling 3).** If
>   `az containerapp hostname list` errors in a prod run, the deploy stops. Two bypasses exist,
>   both exact literal `yes`, and each logs a `##vso[task.logissue type=warning]`:
>   - `API_CUSTOM_DOMAIN_REMOVE=yes`. **By design it also bypasses a failed lookup**, because the
>     deliberate removal (Rollback step 4) intends to drop the binding anyway.
>   - The break-glass `API_CUSTOM_DOMAIN_GUARD_OVERRIDE=yes`, only when az is broken and the
>     deploy can't wait, and **only with Gonzalo's explicit OK**. It stays **absent from the
>     `arggonstores-prod` variable group**: set it as a one-run pipeline variable for that single
>     deploy, never in the group.
> - The override never bypasses a **confirmed** drop. Dev/local runs only warn.
> - Prod deploys are manual-only runs on master (`azure-pipelines.yml` deploy stage), so merges
>   to dev/master never drop the binding. But the **step-1 (#1267) prod deploy will drop it**
>   unless step 2 ships in the **same** deploy with both variables set, or the binding is
>   re-added in the portal afterwards.

Order:
1. **[DONE]** DNS (DNS only / grey): TXT `asuid.api` = the environment's custom domain verification ID,
   CNAME `api` → the Container App FQDN.
2. **[DONE]** Portal: Container App `api` → Custom domains → Add → Managed certificate → `api.arggonstores.com`.
   Wait for Secured; copy the certificate name (Container Apps environment → Certificates →
   Managed certificate).
3. **[DONE — verified 2026-11-13]** MP developer panel: add `https://api.arggonstores.com/api/stores/settings/mercadopago/oauth/callback`
   as a redirect URL (keep the old one while both exist).
4. **[DONE]** Set both variables (clear or update `MERCADOPAGO_REDIRECT_URI`) and deploy, with step 1 and
   step 2 in the same release if step 1 hasn't been deployed yet. Smoke runs on the Container
   App FQDN **and** the custom domain (health, HSTS, unsigned webhook rejected, OAuth callback).
5. **[DONE — verified 2026-11-13]** Last: switch the MP panel webhook URL to `https://api.arggonstores.com/api/webhooks/mercadopago`.

The Container App FQDN keeps serving (ingress unchanged); webhook handling doesn't depend on
the Host header, so notifications for payments created before the switch still arrive on the
old host. CORS preflight and the health/HSTS/webhook/OAuth smoke run on **both** hosts whenever
the domain is bound. `SubdomainMiddleware` never treats `api.*` as a store.

**CSP is not off-by-default (Reviewer L1).** `staticwebapp.config.json` is static (SWA can't
vary headers per deploy), so `connect-src` lists `https://api.arggonstores.com` even while the
variables are unset. It's an exact first-party host, so the change is minimal. The
pre-existing `https://*.azurecontainerapps.io` stays for the transition; the board leaf
`task-csp-drop-azurecontainerapps-wildcard` drops it once the SPA has used api.* for a while.

**Customer sessions on the switch (Reviewer L4).** Moving the SPA `ApiBaseUrl` from the FQDN to
api.* (and back, on rollback) loses the API cookies scoped to the old host (customer session,
antiforgery, the OAuth `__Host-` nonce of a flow in progress). Customers log in once more;
announce it together with the step-1 re-login.

**Managed certificate renewal (Architect H3).** ACA renews managed certificates automatically
(HTTP/CNAME validation against the app). Since 2026-11-12 `api` runs with `MinReplicas = 1` (one
always-warm replica), so HTTP validation never hits a scaled-to-zero app. Watch the **first
renewal** (about 6 months after issuance; portal → environment → Certificates shows the expiry);
the previous fallback (raising `MinReplicas` and redeploying) is already the current setting.

### Rollback
Every MercadoPago preference created while api.* is the public base carries
`notification_url = https://api.arggonstores.com/api/webhooks/mercadopago?...`
(`MercadoPagoGateway.BuildWebhookUrl`). Moving the panel webhook doesn't change those, and
`Reconcile__Enabled` is false in prod, so **removing the binding early strands those payments'
notifications**. `<api-container-app-fqdn>` below is the Container App's default host. Print it
live (read-only):
`az containerapp show -n api -g ArggonStoresProd --query properties.configuration.ingress.fqdn -o tsv`.
As of 2026-11-10 it is `api.ashypebble-004eaa31.brazilsouth.azurecontainerapps.io`.

1. **Keep the binding, move new traffic back.** Set `API_PUBLIC_HOST=<api-container-app-fqdn>`
   and **leave** `API_CUSTOM_DOMAIN`, `API_CUSTOM_DOMAIN_CERTIFICATE`, DNS and the certificate
   as they are. Set `MERCADOPAGO_REDIRECT_URI` to
   `https://<api-container-app-fqdn>/api/stores/settings/mercadopago/oauth/callback`, or clear it
   (a prod deploy fails if it is still on api.*). Then deploy:
   - the SPA `ApiBaseUrl`, the `notification_url` of new payments and the default OAuth callback
     go back to the FQDN;
   - api.* keeps serving, and the smoke still checks both hosts.

   In the MP panel, switch the webhook URL back to the FQDN; keep both OAuth redirect URLs
   registered.
2. **Drain window: wait until nothing in flight can still notify api.\*.** Start the clock at
   the rollback step-1 deploy (the last moment a payment could be created with an api.*
   `notification_url`). Inputs, so the window can be recomputed if MP changes:
   - **MP notification retries:** MP retries an unacknowledged notification at +15 min, +30 min,
     +6 h, +48 h, then every 96 h up to the 8th attempt. That adds up to 342 h 45 min, about
     **15 days**. Source:
     [MP Developers, Checkout Pro payment notifications](https://www.mercadopago.com.mx/developers/es/docs/checkout-pro/payment-notifications)
     (retry diagram); see also
     [Webhooks](https://www.mercadopago.com.ar/developers/es/docs/your-integrations/notifications/webhooks).
   - **Longest pending-payment expiry among the methods ArggonStores offers:**
     - Storefront payments are Checkout Pro preferences (`MercadoPagoGateway.CreatePreferenceAsync`)
       with no payment-method exclusions. That means cards, account money and **offline tickets
       (Rapipago / Pago Fácil)**, which `PaymentService.IsInReview` notes "stay pending for days".
     - The preference's `expiration_date_to` is the order's `CreatedAt` +
       `Orders:Reservation:CardTtlMinutes`, which is **60 min** (`appsettings.json`,
       `PaymentRetryPolicy`, `PaymentService.cs` `ExpiresAt`). That only bounds when a payment
       can *start*.
     - A ticket issued in that hour stays payable until its own `date_of_expiration`. The code
       never sets it (no `date_of_expiration` in `MercadoPagoGateway`), so **MP's Checkout Pro
       default applies, and MP doesn't document that default**.
     - MP documents offline-ticket expiry as configurable from 1 to 30 days and recommends 3 days
       ([Rapipago y Pago Fácil](https://www.mercadopago.com.ar/developers/es/docs/checkout-api-orders/payment-integration/websites/rapipago-pagofacil),
       [Cambiar fecha de vencimiento](https://www.mercadopago.com.ar/developers/es/docs/checkout-pro-preferences/additional-settings/expiration-date)).
     - **30 days: documented max; default unstated.** MercadoPago's docs give no default for
       Checkout Pro tickets (checked 2026-11-10):
       - [Checkout Pro, expiration date](https://www.mercadopago.com.ar/developers/es/docs/checkout-pro-preferences/additional-settings/expiration-date):
         lets you customize the expiry, but states no default value.
       - [Payment methods](https://www.mercadopago.com.ar/developers/es/docs/sales-processing/payment-methods):
         the offline methods available in Argentina.

       So the window uses the maximum.
     - Card / account-money payments resolve synchronously or within the retry window
       (`in_process` reviews), so they don't extend it.
   - **Resulting window: 30 + 15 = 45 days** after the rollback step-1 deploy. It shortens
     **only** after an Engineer leaf (refresh-24) sets `date_of_expiration` explicitly on
     preferences: the window becomes that value + 15 days, counted from the first deploy
     carrying it. Not from an MP answer or a test ticket.
3. **Removal gate: ALL THREE are required before setting `API_CUSTOM_DOMAIN_REMOVE=yes`.**
   - **(a) DB open-orders check = 0.** Read-only, prod DB, read-only role, after the drain
     window:
     ```sql
     -- orders created while api.* was the public base that are still not final
     SELECT count(*), max("CreatedAt") FROM "EcommerceOrders"
     WHERE "CreatedAt" >= '<step-2 deploy time, UTC>' AND "CreatedAt" < '<rollback step-1 deploy time, UTC>'
       AND "PaymentStatus" IN (0, 1);   -- Pending, Authorized
     ```
   - **(b) MP reconcile = zero drift.** This is a one-off read-only check, **owned by Data** (not
     DevOps). It catches webhooks that never arrived, where the row looks
     closed or expired while MP has the payment approved.
     - Scope: every order/payment created in the api.* window (same time bounds as (a)).
     - For each, query MP read-only with the store's credentials:
       `GET /v1/payments/search?external_reference=<orderId>`.
     - Compare MP's status with `EcommerceOrders.PaymentStatus` / `PaymentTransactions.Status`.
       Any approved, refunded or charged-back payment that the DB doesn't reflect counts as drift.
     - Result required: zero drift, or every drift fixed and re-checked.
   - **(c) Gonzalo's explicit OK** after (a) and (b) are reported.

   The MP panel's webhook log (Tus integraciones → app → Webhooks) also shows recent deliveries
   to api.* as a sanity check.
4. **Remove.** Clear `API_PUBLIC_HOST`, `API_CUSTOM_DOMAIN` and `API_CUSTOM_DOMAIN_CERTIFICATE`.
   Set `API_CUSTOM_DOMAIN_REMOVE=yes` for that one deploy (the guard stops it otherwise), deploy,
   then clear `API_CUSTOM_DOMAIN_REMOVE`. ACA keeps the managed certificate resource; delete it
   and the DNS records afterwards if no longer needed.

**Was the binding dropped? (read-only)**
- `az containerapp hostname list -g ArggonStoresProd -n api -o table` should list
  `api.arggonstores.com` with binding type `SniEnabled`.
- Portal: Container App `api` → Custom domains shows it **Secured**.
- `curl -sSI https://api.arggonstores.com/health/live` should return 200 with a valid cert. Once
  the binding is gone, ACA answers 404 for an unknown host, or TLS fails.
- The deploy log shows the guard line `Bound custom domains: ... (kept by this deploy)`.

## Zero-percent API rollout (API_REVISION_ROLLOUT=labeled)

Optional, off by default, and set **per run** (never in the variable group): queue-time
parameters of the manual master run, mapped only on `deployProd` (quoted env).

| Parameter | Default | Effect |
|---|---|---|
| `apiRevisionRollout` | `off` | `off` = today's behavior (Single revision mode, 100% to the new revision at once, SPA published, no rollout command). `labeled` = the new `api` revision lands at 0% traffic behind label `rel` (pinned to it **by name**), is smoked on its label URL, and the run **stops there**: the previous revision keeps 100% and the SPA is **not** published. |
| `apiRevisionRollout` = `cutover` | | The Day C cutover after a hold, as **its own pipeline run of the held commit** (same `arggonstores-prod-azure` service connection and `production` approval). No migrations apply, no `aspire deploy`, no db-scripts. It reads the held revision (`rel` pinned by name) and the one at 100% from Azure (no free-text input), refuses before anything changes unless the held revision's `ARGGON_RELEASE_COMMIT` equals this run's `BUILD_SOURCEVERSION`, re-runs the label smokes, shifts by name, checks the public hosts, publishes the SPA built in this run, then bakes and retires. |
| `apiTrafficShift` | `false` | Only with `labeled` (otherwise the deploy stops before anything changes). After the label smokes pass, shift 100% to the new revision by name, run the public-host checks, then publish the SPA, in the same run. |
| `apiPrevBakeMinutes` | `10` | `0`, `5`, `10` or `15` (the deploy job has a 55-minute timeout). After a shift, how long the previous revision stays active (instant rollback) once the SPA is published; then it is deactivated. |
| `apiSecurityFix` | `false` | For a release that fixes a vulnerability: deactivate the previous revision right after the public-host smokes, before the SPA publish, with no bake window. |

A labeled deploy records its commit on the new revision: the AppHost sets env
`ARGGON_RELEASE_COMMIT=<BUILD_SOURCEVERSION>` on `api` (only with `api-previous-revision`; an off
deploy has no such env). Revision templates are immutable, so this binds the held revision to the
commit it was built from.

`migrateOnly=true` never deploys, so these parameters do nothing there; a run that sets any of
them with `migrateOnly` gets a warning step (`migrateOnly=true ignores apiRevisionRollout, ...`).
Any other `API_REVISION_ROLLOUT` / `API_TRAFFIC_SHIFT` / `API_PREV_BAKE_MINUTES` /
`API_SECURITY_FIX` value stops the deploy before anything changes.

How it works (`deploy-prod.sh` + `scripts/deploy/api-revision-rollout.sh`):

1. **Before migrations (read-only):** the binding guard runs as always, then
   `api-revision-rollout.sh current` reads the one active revision at 100%
   (`az containerapp revision list ... trafficWeight==100`). Zero or several = stop. More than two
   active revisions = warning (each one is publicly reachable, see Clean-up).
2. **`aspire deploy`** gets `Parameters__api-previous-revision=<that revision>`. The AppHost then
   publishes `activeRevisionsMode: 'Multiple'` and
   `traffic: [{revisionName: <prev>, weight: 100}, {latestRevision: true, weight: 0, label: 'rel'}]`.
   Only the revision mode and the traffic list change: `external`, the target port and
   `customDomains` (api.arggonstores.com) are declared exactly as before, so the binding stays.
   Without the parameter the Bicep has no traffic block and Single mode.
3. **After deploy:** the hostname list must still show the custom domain (when set); the new
   revision must be ready and Healthy; `api-revision-rollout.sh label` checks the split is
   previous=100 / new=0 and **pins `rel` to the new revision by name**
   (`az containerapp revision label add --revision <new>`), so the label no longer follows
   "latest" (Security S1). A new revision that already has traffic stops the deploy, unsmoked.
4. **Label smokes:** health, CORS preflight, admin register, login, logged-in read, 401, HSTS,
   `ready-mp`, OAuth callback and unsigned webhook run against
   `https://api---rel.ashypebble-004eaa31.brazilsouth.azurecontainerapps.io` (three dashes). Any
   failure exits non-zero with the previous revision still at 100%: nothing to roll back.
5. **Hold or shift.**
   - **Hold** (no `apiTrafficShift`): the run prints `Label smokes PASSED for <new> ...`,
     `HOLDING at 0% (<new> at 0% behind label rel, <prev> keeps 100%)`, the exact cutover command
     and the abort command. It still runs the custom-domain checks, the fallback check and waits for
     the db-scripts job, then **skips the SPA publish** (`Publish WASM POS: SKIPPED`) and exits 0.
     Nothing user-facing changes: the public hosts and the storefront keep the old API and old SPA.
   - **Shift** (`apiTrafficShift=true`, or a later `apiRevisionRollout=cutover` run):
     `api-revision-rollout.sh shift <new> <prev>` (below), the public-host checks (step 6), then
     the SPA publish, then the bake window and retire.
6. **Public hosts after the shift:** health on the FQDN, the revision check, CORS on the FQDN
   and the custom domain, OAuth callback and webhook on the FQDN, the hostname list again, then the
   existing custom-domain checks. MercadoPago OAuth callbacks and webhooks always reach the
   revision with 100% (never the label), so they are only proven on the new code here. A failure
   here exits non-zero, prints the rollback command, and the SPA is **not** published.

**What `shift <new> <prev>` checks before moving traffic** (read-only; any mismatch exits 1 with
`Cutover refused, traffic NOT changed`):
- label `rel` is on exactly one traffic entry, and that entry names `<new>` (not `latestRevision`,
  not another revision);
- `<new>` is still the latest revision of `api`, i.e. no revision was created after the smokes
  (an env, secret or scale edit, `az containerapp update` during a hold);
- `<new>` is active and Healthy;
- the split is still `<prev>`=100 / `<new>`=0.

Then it runs `az containerapp ingress traffic set --revision-weight <new>=100 <prev>=0` (by name,
never by label or latestRevision), verifies both weights, and prints the rollback with both
names. **What it does not check:** that the label smokes passed (it does not re-run them), the
FLAGS-OFF re-read or check-app-role (go/no-go #2), or that the image is the commit you approved
beyond "the revision that was smoked in that deploy". That is why the cutover below requires
reading the hold run's log first.

**Clean-up (Security S2).** In Multiple mode every *active* revision answers on its own public
revision URL (`api--<suffix>.<env domain>`) whatever its weight, against the prod DB. So:
- right after a verified shift, `shift` deactivates every active revision except `<new>` and
  `<prev>` (never one with traffic); a failure there is a warning and exit 3 (shift done), and the
  pipeline run / cutover fails at the end so it is not missed;
- `<prev>` stays active for the bake window (`apiPrevBakeMinutes`, default 10 minutes, after the
  SPA is published) so the rollback below is instant, then `api-revision-rollout.sh retire <prev>
  <new>` deactivates it (only when `<new>`=100 / `<prev>`=0);
- with `apiSecurityFix=true` (or `API_SECURITY_FIX=true` on the cutover) `<prev>` is retired right
  after the public-host checks, before the SPA, with no bake window;
- if a retire fails or the job times out during the bake, deactivate by hand:
  `az containerapp revision deactivate -g ArggonStoresProd -n api --revision <prev>`;
- if the **SPA publish fails after the shift** (Security S8), the run fails and prints
  `retire it with ... api-revision-rollout.sh retire <prev> <new>` (or the API rollback): `<prev>`
  stays active and publicly reachable until you do one of the two. Decide right away (roll back, or
  retire and fix forward); the SPA goes out with the next deploy of that commit.

**Required before the first prod labeled run (Architect H2).** Two Azure behaviours are only
simulated by the harness. Prove both, either in the dev rehearsal
([api-revision-rollout-dev-rehearsal.md](api-revision-rollout-dev-rehearsal.md), needs Gonzalo's OK)
or as the first Day C observations, and fix the code before any cutover if either differs:
1. **`revision label add` moves `rel` off the AppHost's `latestRevision` entry.** After the hold,
   `az containerapp ingress traffic show -g ArggonStoresProd -n api -o json` must show `rel` on the
   entry with `"revisionName": "<new>"` only (the `latestRevision` entry without a label). If not,
   the hold already failed closed (`label` stops; `<prev>` keeps 100%).
2. **`az containerapp revision deactivate` accepts a 0% revision that still has a traffic entry**
   (clean-up, `retire`, `abort`). After the cutover and retire,
   `az containerapp revision list -g ArggonStoresProd -n api --query "[?properties.active].name" -o tsv`
   must show only `<new>`. **Fallback** if Azure refuses: remove the old revision's traffic entry
   first, then deactivate it. `ingress traffic set` only changes weights of listed entries, so
   rewrite the traffic list from the **full current ingress object** (a partial ingress PATCH
   could drop `customDomains`, #1268). This is the helper's `drop-entry` subcommand (the dev
   rehearsal plan, **step 7**, runs the same command):
   ```bash
   AZURE_RESOURCE_GROUP=ArggonStoresProd scripts/deploy/api-revision-rollout.sh drop-entry <prev> <new>
   ```
   The rules (Architect H3/H6/N4, Security P3-2):
   - GET and PATCH the app with `az rest` at the **same, explicitly pinned api-version**:
     `ACA_API_VERSION=2025-10-02-preview` in the helper, which is the version the deploy Bicep uses
     for `Microsoft.App/containerApps` (generated by Aspire.Hosting.Azure.AppContainers 17.0.0,
     `api/api.bicep`; `deploy-gates-yaml.test.sh` pins both, so a package bump forces a re-check).
     Verified 2026-11-25 against the restored 17.0.0 package and generated Bicep: the api-version
     is unchanged. The client integration `Aspire.Azure.Npgsql.EntityFrameworkCore.PostgreSQL`
     stays at 13.6.5 (no stable 17.0.0 on NuGet). Never `az containerapp show` for the GET: its
     api-version can differ.
     Before the PATCH the helper checks that the pinned GET has every non-empty ingress field
     that `az containerapp show` returns, and the same `customDomains` (H6). Otherwise it stops.
   - Before the PATCH, assert from that GET that exactly one entry names `<prev>`, has weight 0
     and **no label**, and that the remaining weights sum to 100. Otherwise the helper exits 1
     and sends no PATCH.
   - The PATCH body is `properties.configuration.ingress` from the same GET with only that one
     traffic entry filtered out. The wait for `provisioningState` `Succeeded` is capped (60
     checks 5 s apart, `ROLLOUT_WAIT_TRIES` / `ROLLOUT_WAIT_SECONDS`) and stops at once on
     `Failed` or `Canceled`.
   - Prove nothing else changed (before vs after, each with the same GET): all of
     `properties.configuration` except `ingress.traffic` (secrets by name only, registries,
     dapr, `customDomains`), `properties.template`, `latestRevisionName`, the active-revision list
     (no new revision), and `az containerapp hostname list` with its bindings. The traffic list
     must equal the old one minus `<prev>`. Stop if any differs. The message names the section,
     never values.
   - Only then `az containerapp revision deactivate` on `<prev>`, checked with the revision list.
   - The snapshots are kept in a `mktemp -d` directory (mode 700), removed on exit. Secret values
     are dropped before anything is written.
   - **No parallel changes (Security P3-B):** the GET and the PATCH use no If-Match/ETag, so a
     deploy, pipeline run or ingress/traffic edit on `api` during `drop-entry` could be
     overwritten. Run nothing else on the app meanwhile. The helper prints this warning before
     its first GET.
   - **customDomains before and after (Architect R2, Reviewer 5847502466):** after the PATCH the
     cross-check against `az containerapp show` runs again, and the helper prints `customDomains
     before: ... | after: ...` (names only).
   - **Failures: do NOT re-run blindly (Architect M1, Reviewer 5847502466):** every failure after
     the PATCH was sent exits 1 and says "Do NOT re-run drop-entry blindly: check by hand ... and
     decide the next step with the Architect". That covers a PATCH that returned an error (ARM may
     still have applied it), a Failed state or the wait cap after the PATCH, and `After the PATCH
     these changed`.
   - **Re-run (N4/M1):** if the entry is already gone, there is no second PATCH. The helper repeats
     every check it still can: the entry is gone, the rest sums to 100 with `<new>`=100, the
     ingress-field and `customDomains` checks against `az containerapp show`, hostname bindings =
     customDomains, the configuration/template projection (secret names, registries, revision mode,
     containers and env by name/secretRef) against `az containerapp show`, and `latestRevisionName`
     = `<new>`. Those live checks can't see a value that changed in both the GET and `show`, so
     if `<prev>` is still active it then **refuses to deactivate** (exit 1) unless the run sets
     `DROP_ENTRY_REVERIFIED=<prev>` (the exact previous revision name; `yes` or another revision
     is refused) **and** `DROP_ENTRY_BEFORE` / `DROP_ENTRY_BEFORE_SHA` from run 1.
   - **Kept before-state (Architect P-1/H2/H4, Security P3-C/P2-1):** before the PATCH, run 1
     writes its before-state (all of `properties.configuration` except `ingress.traffic`, so
     every ingress field; `properties.template`; `latestRevisionName`; the traffic list minus
     `<prev>` with labels; hostname bindings; active revisions) to a file. **No literal value is
     stored:** every scalar leaf (env values, probe headers, scale-rule metadata, ports, names,
     ...) is replaced by `sha256:<hex>` of a per-file random salt plus the value, so the structure
     and field names stay and a leaf-by-leaf diff still names the field. The salt is stored in
     the file, so low-entropy values (ports, booleans, replica counts, image tags, revision names)
     stay guessable from it: that is why the file is mode 600, never shared and deleted when done
     (Security P3-2). The plain header holds
     `schema` 2, `prev`, `new`, `apiVersion`, `subscription`, `resourceGroup`, `appId` and the
     salt. The file is created exclusively (noclobber, so a planted file or symlink fails the
     run), mode 600 from creation, in `DROP_ENTRY_KEEP_DIR` (default `~/drop-entry-keep`, mode
     700, yours, never the trap-cleaned temp dir). The keep dir is refused when its resolved path
     is under `/workspace` or inside a git repository (work tree, `.git` or bare repo: a `.git`
     in any parent, or `git rev-parse --git-dir` with discovery-limiting env unset; any git error
     also refuses). The helper prints only `DROP_ENTRY_BEFORE=<path>
     DROP_ENTRY_BEFORE_SHA=<sha256>`, never the content. On the acked re-run it fails closed if
     either is missing, the file is not a regular readable file, is not mode 600 or not yours;
     it then copies the file into its private temp dir and hashes and reads only that copy,
     refusing a sha256 mismatch, another prev/new/api-version, or a header whose subscription,
     resource group or app id is not the current target. It then diffs the app now (hashed with
     the file's salt) against the file; any difference apart from the removed entry is `STOP`,
     exit 1, with field names only, never values (all differences are counted; the first 40 are
     listed, then `+N more`).
   - **Deleted once done (Architect H3, Security P2-1):** once the PATCH is verified (by run 1
     itself, or by the acked re-run's diff) and `<prev>` is inactive, the helper deletes the kept
     file and prints `Before-state deleted ... Record DROP_ENTRY_BEFORE_SHA=<sha256> in the
     decision.` Record that sha256 in the decision. A run that stops earlier leaves the file for
     the re-run. After the bake window closes, delete whatever is left (`rm -f --
     ~/drop-entry-keep/drop-entry-*.json`, then `rmdir ~/drop-entry-keep`).
   - **Check by hand against baselines from before the PATCH (Reviewer 5847913507),** not only
     the live `az containerapp show` (it would also be empty if the PATCH had dropped a binding):
     run 1's kept before-state file and its sha256, and the hold / Day C `az containerapp
     hostname list` output in that run's log (prod: `api.arggonstores.com`) against the hostname
     list now. The refuse message names both.
   - **Decision order (Architect P-1, Security P2-1):** keep run 1's output. When asking for the
     Architect's decision, share only the kept file's path and sha256 (plus any `STOP` field
     names), never the file itself, and record the decision before the acked run. Dev first
     (rehearsal step 7d); the prod run needs Gonzalo's OK.
   - **Per-run, interactive only (Architect H-a, Security P3-D):** the ack and the two BEFORE
     variables go on the command line of that one run, from an interactive terminal. They are
     never set in the variable group, a pipeline variable, a profile or a file. The helper refuses
     them when `TF_BUILD`, `CI`, `GITHUB_ACTIONS`, `AGENT_ID`, `BUILD_BUILDID` or
     `SYSTEM_TEAMFOUNDATIONCOLLECTIONURI` is set, or when stdin is not a tty; there is no
     override (the test harness uses a real pseudo-terminal). If `<prev>` is already inactive,
     the re-run does nothing.

   Run the fallback on dev first; on prod it needs Gonzalo's OK like any manual ingress change.

`DRY_RUN=1` runs step 1 and prints the plan; it never changes the revision mode, traffic, labels
or revisions. Ingress is never disabled (that would drop `customDomains`).

### Self-signup gate and admin-provision read-backs (Day B and Day C)

Security #1299 P2-2 / Legal condition 3: the Day C admin step in `deploy-prod.sh` must
**never** open the self-signup / agreement-publication gate, not even briefly during
the deploy window, and must not use public self-signup (`POST /api/stores/register`).
The script verifies the existing admin with the login smoke test only. Do not set or
toggle either env var (any letter case) to provision.

PR #1305 renames the switch from `MerchantAgreement:SelfSignupEnabled` (env
`MerchantAgreement__SelfSignupEnabled`) to `MerchantAgreement:Published` (env
`MerchantAgreement__Published`, default `false`). After #1305 the old key is no
longer read, but a leftover or mixed-case value on **either** key is still STOP
until we are sure the running image ignores the old name. Read back **both**.

**Day B (07:25–07:33 ART) env read-back, and the same check on Day C before the
deploy, on the new 0% `rel` revision, and after cutover.** Read-only; prints only
matching env names, never values of other secrets. Match **both** names
**regardless of case** (`jq ascii_downcase`): a lowercase or mixed-case key opens
the gate too.

```bash
# Current (Day B / Day C 07:25) api revision:
az containerapp show -g ArggonStoresProd -n api \
  --query "properties.template.containers[].env[]" -o json \
| jq -r '.[] | select((.name | ascii_downcase) == "merchantagreement__selfsignupenabled"
                   or (.name | ascii_downcase) == "merchantagreement__published")
         | "\(.name)=\(.value // ("secretRef:" + (.secretRef // "?")))"'

# Day C, after the hold labels the new revision rel (no rel before §8.2 step 2):
az containerapp revision show -g ArggonStoresProd -n api --revision <new-0%-revision> \
  --query "properties.template.containers[].env[]" -o json \
| jq -r '.[] | select((.name | ascii_downcase) == "merchantagreement__selfsignupenabled"
                   or (.name | ascii_downcase) == "merchantagreement__published")
         | "\(.name)=\(.value // ("secretRef:" + (.secretRef // "?")))"'
```

**OK:** no line (both names absent) or every printed line is `=false` (any case,
e.g. `=false` / `=False`). **STOP** if **either** key is `true`, empty, a
`secretRef`, any other value, unreadable, or a differently cased name whose value
is not false. Either one true is STOP.

**Post-Day C** (new image up: on the `rel` label URL after the hold, and again on
the public host after cutover): `GET /api/stores/agreement-versions` (optional
`?locale=es-AR`) must return **HTTP 200** with `selfSignupOpen: false`. Anything
else is **STOP** (non-200, missing/null/true field, or a failed request).

```bash
# After cutover (public host). On the 0% revision, use the label URL
# https://api---rel.ashypebble-004eaa31.brazilsouth.azurecontainerapps.io instead.
_av="$(mktemp)"
trap 'rm -f "$_av"' EXIT
code="$(curl -sS -o "$_av" -w '%{http_code}' --max-time 15 \
  "https://api.arggonstores.com/api/stores/agreement-versions?locale=es-AR")"
[ "$code" = "200" ] && jq -e '.selfSignupOpen == false' "$_av" \
  || { echo "STOP: agreement-versions HTTP $code, selfSignupOpen is not false" >&2; exit 1; }
```

On Day B / Day C 07:25 the running master image may predate #1299 and omit
`selfSignupOpen`; a missing field on that image is not a STOP (treat it as closed).
Once the Day C image is up, HTTP 200 with `selfSignupOpen: false` is required.

### Legal-conditioned feature flags read-back (Day B and Day C)

Legal's release gate requires every Legal-conditioned toggle to read **false** on the running
prod revision — at the Day B 07:25–07:33 ART precheck, on Day C before the deploy, on the new 0%
`rel` revision after the hold, and after cutover. A missing variable is fine (the C# defaults are
false). Match names **regardless of case**; **STOP** on `true`, an empty value, any other
non-false value, an unreadable value, or a `secretRef` whose target is not false.

This read-back is the control: the `arggonstores-prod` variable group is not in the repo, and the
release must ship with every one of these off. Do not "fix" a failed smoke by flipping a key.

```bash
# Current (Day B / Day C 07:25) api revision; repeat on the 0% rel revision with
# `az containerapp revision show -g ArggonStoresProd -n api --revision <new>` and after cutover.
az containerapp show -g ArggonStoresProd -n api \
  --query "properties.template.containers[].env[]" -o json \
| jq -r '.[]
  | (.name | ascii_downcase) as $n
  | select($n | IN(
      "retention__operationalpurgeenabled",
      "billing__platforminvoicingenabled",
      "billing__subscriptionsenabled",
      "billing__selfservicecancelenabled",
      "billing__acuseemaildeliveryenabled",
      "billing__constanciaemaildeliveryenabled",
      "billing__constanciaviewenabled",
      "billing__arrepentimientoautorefundenabled",
      "billing__arrepentimientoliverefundsenabled",
      "billing__monotributotripwireenabled"))
  | "\(.name)=\(.value // ("secretRef:" + (.secretRef // "?")))"'
```

**OK:** no line (all absent) or every printed line is `=false` (any casing, e.g. `=False`).
**STOP** on any `=true`, `=`, `=1`, `=yes`, `=secretRef:*`, or any other value; report the key
name and re-read before proceeding. The same list is the Day C go/no-go #2 FLAGS-OFF check.

### Day C: hold, go/no-go #2, cutover

1. **Hold run:** manual master run with `apiRevisionRollout=labeled`, `apiTrafficShift=false`
   (`apiSecurityFix=true` if the release fixes a vulnerability). The run ends green with
   `HOLDING at 0%`, `Publish WASM POS: SKIPPED` and the SPA unchanged. Note the commit it prints
   (`Held revision <new> records release commit <sha>`).
2. **Confirm the label smokes passed in that run's log**: the `deployProd` step is green and shows
   `Label smokes PASSED for <new> on https://api---rel...` and `HOLDING at 0%`. Check the two
   required Azure behaviours above (item 1 here: `rel` on the entry naming `<new>`).
3. **Hold window (Security S4):** during the hold the label URL publicly serves code that is not
   approved yet, against the prod DB. Keep the hold to the Day C window (go/no-go #2 the same
   day, at most 4 hours). If go/no-go #2 is not reached in time or is a no-go, end the hold:
   ```bash
   AZURE_RESOURCE_GROUP=ArggonStoresProd scripts/deploy/api-revision-rollout.sh abort <new> <prev>
   ```
   (only with `<new>`=0 / `<prev>`=100: removes `rel` and deactivates `<new>`; traffic unchanged;
   az only, no build and no SWA token).
4. **Go/no-go #2** (FLAGS-OFF re-read on `api` and the `rel` revision; SelfSignup
   and Published env read-back, case-insensitive on both keys, each absent or
   false, either one true is STOP; after the new image is up,
   `GET /api/stores/agreement-versions` HTTP 200 with `selfSignupOpen: false`;
   check-app-role vs the B-0 baseline) and Gonzalo's OK. See the Self-signup
   read-back section above.
5. **Cutover run (Security S7):** queue a manual run of the pipeline on `master` **at the held
   commit** `<held sha>` (the `Held revision <new> records release commit <sha>` line of the hold
   run) with `apiRevisionRollout=cutover`, `apiTrafficShift=false`, and the same `apiPrevBakeMinutes` /
   `apiSecurityFix`. It needs the same checks as any deploy: environment `production` 2/12/15 (approval, master-only branch control, exclusive lock), service connection `arggonstores-prod-azure` 13 (plus Branch control 4) and variable group `arggonstores-prod` 14 (plus Branch control 6).
   Nothing pending is expected: if the release's expected pending list is set (`EXPECTED_PENDING`
   in the group or `release/expected-pending.txt`), the read-only pending-list gate fails closed
   on a cutover run, so clear it after the hold (Gonzalo's change). The run, in order:
   - refuses (exit 1, nothing changed) unless the held revision's `ARGGON_RELEASE_COMMIT` equals
     `BUILD_SOURCEVERSION` and the checkout is that commit;
   - `apply-migrations.sh verify` (read-only: nothing pending for this commit);
   - re-runs the label smokes on `https://api---rel...` (it does **not** re-pin the label);
   - `shift` with the S1 checks above (pinned by name, still latest, active + Healthy, split
     100/0), by name; clean-up of older revisions;
   - the public-host checks (step 6); a failure prints the rollback, and the SPA is not published;
   - (security fix) retire `<prev>`; then **the SPA publish built by this run from this commit**
     (`publish-spa.sh`; the SWA token goes to the CLI through `SWA_CLI_DEPLOYMENT_TOKEN`, never
     argv); then the bake window and retire `<prev>`.

   There is no workstation cutover: the hold prints only these pipeline instructions.

   **Queuing at the held commit (Architect H5).** Checked read-only on 2026-11-10 (no run
   queued): pipeline definition 1 (`Arggon.ArggonStores`, `azure-pipelines.yml`) is backed by the
   GitHub repo `Arggon/ArggonStores` through a GitHub service connection, default branch
   `refs/heads/master`. Every deploy-stage checkout is `fetchDepth: 1`. Azure DevOps documents a
   commit pin for manual runs: the Runs API `resources.repositories.self.version`, `az pipelines
   run --commit-id`, and the optional **Commit** field under Branch/tag in the Run pipeline pane.
   The agent's GitHub provider fetches a pinned commit by SHA (`git fetch origin +<sha>`), so a
   shallow checkout of a commit that is no longer master's tip works. The YAML (and so the
   `cutover` value) is read at that commit. This is confirmed from the docs and the agent source,
   **not by a real pinned run** of this pipeline, so:
   - **UI:** Pipelines > `Arggon.ArggonStores` > Run pipeline > Branch/tag `master` > **Commit**
     `<held sha>` (full 40 characters) > set the four parameters > Run. If the pane shows no
     Commit field, use the API, or run the cutover before master moves.
   - **API** (Gonzalo's own credentials, never a printed token): `POST
     https://dev.azure.com/ArggonStores/c860ae91-1952-4d9b-86b0-18e4457b370a/_apis/pipelines/1/runs?api-version=7.1`
     with body
     `{"resources":{"repositories":{"self":{"refName":"refs/heads/master","version":"<held sha>"}}},"templateParameters":{"apiRevisionRollout":"cutover","apiTrafficShift":"false","apiPrevBakeMinutes":"10","apiSecurityFix":"false"}}`
     (use the hold's bake and security-fix values). CLI equivalent: `az pipelines run --id 1
     --branch master --commit-id <held sha> --parameters apiRevisionRollout=cutover
     apiTrafficShift=false apiPrevBakeMinutes=10 apiSecurityFix=false`.
   - **Before approving `production`**, check the run summary: its commit must be `<held sha>`
     (`Build.SourceVersion`). If it isn't, reject the approval.
   - **Real pinned run (Architect H5, Day C checklist item):** the pin is still unproven, so
     the cutover queue on Day C is that proof. Record it in the Day C log:
     1. Queue the cutover pinned to the held commit, from the UI **Commit** field or with
        `az pipelines run --org https://dev.azure.com/ArggonStores --project ArggonStores --id 1
        --branch master --commit-id <held sha> --parameters apiRevisionRollout=cutover
        apiTrafficShift=false apiPrevBakeMinutes=<hold value> apiSecurityFix=<hold value>
        --query "{id: id, sourceVersion: sourceVersion, sourceBranch: sourceBranch}" -o json`.
        Use Gonzalo's own login and never print a token.
     2. Before approving `production`, read the queued run back (read-only):
        `az pipelines runs show --org https://dev.azure.com/ArggonStores --project ArggonStores
        --id <run id> --query "{sourceVersion: sourceVersion, sourceBranch: sourceBranch}" -o json`.
        `sourceVersion` must equal `<held sha>` (all 40 characters) and `sourceBranch` must be
        `refs/heads/master`. In the run log, the `Gate: checkout is BUILD_SOURCEVERSION (every prod
        run)` step must print `Run commit check passed: checkout HEAD = BUILD_SOURCEVERSION =
        <held sha>`.
     3. If `sourceVersion` is not `<held sha>`, reject the approval: the pin is not honoured.
        Cancel the run, and from then on run the cutover **before master moves** (the fallback
        below). Write the result (honoured or not, run id, sourceVersion) in the Day C log and in
        the leaf task; it closes H5.
   - **Fail-closed either way:** if the pin is not honoured, or master moved and the run took
     master's HEAD, then `BUILD_SOURCEVERSION` is not the held commit. The cutover then refuses
     before any change ("Cutover refused, nothing changed", harness case `cutover run (S7):
     held revision from another commit`). If pinning turns out not to work, run the cutover
     **before master moves**: no merges to master between the hold and the cutover.
6. Check the second required Azure behaviour (only `<new>` active after the retire).

**Rollback after the shift** (while `<prev>` is still active, i.e. during the bake window):
```bash
az containerapp ingress traffic set -g ArggonStoresProd -n api --revision-weight <prev>=100 <new>=0
az containerapp ingress traffic show -g ArggonStoresProd -n api -o table   # confirm <prev> = 100
```
After `<prev>` was retired, activate it first:
`az containerapp revision activate -g ArggonStoresProd -n api --revision <prev>`, then the same
`traffic set`. The deploy log prints both revision names (`Traffic shifted: <new>=100%,
<prev>=0% (rollback: ...)`). The SPA was published after the shift, so after an API rollback
check that the old API serves the new SPA, or re-publish the previous commit's SPA. Then check
`/health/ready` and the login smoke on the FQDN and api.arggonstores.com. Same schema caveat as
any revision rollback (prod-deploy-strategy.md §8): the previous image must work with the
migrations already applied. A later run with `apiRevisionRollout=off` makes that deploy Single
mode, and ACA deactivates the older revisions.

**db-scripts during a hold (Security S5, Architect ruling):** stays as it is. The deploy starts
`az containerapp job start --name db-scripts` with no command or args, and
`ArggonStores.DbScripts` with no command prints usage and exits 0 before it builds the host or
opens a DB connection; its real commands (`check-missing-store-prices`, `backfill-payment-ids`) are
only started by hand. Migrations and grants are applied and verified before `aspire deploy`, the
same on a hold, a shift or off. **Rule:** if the deploy ever starts db-scripts with a real command
(any write, migration or grant), that start must be gated on the shift or moved to `migrateOnly`,
and the change needs a new Architect gate. A cutover run does not start db-scripts.

Checks: tests in `scripts/tests/apply-migrations.test.sh` (script side, apex gate,
`set-canonical-origin.sh`, and `canonical-host.js` behavior via node when installed),
`tests/ArggonStores.Web.Tests/IndexHtmlCanonicalHostTest.cs` (placeholder off by default, script
first and synchronous),
`tests/ArggonStores.E2E.Tests/AppHostPublishCorsOriginsTests.cs` (published bicep) and
`MercadoPagoOAuthStateTests` (two allowed origins at runtime); step 2:
`AppHostPublishApiCustomDomainTests`, `SubdomainMiddlewareTests`, the CSP test in
`PaymentPageScriptIntegrityTests` and the API_CUSTOM_DOMAIN / binding guard / API_PUBLIC_HOST
cases in the apply-migrations harness; zero-percent rollout:
`AppHostPublishApiZeroPercentRolloutTests`, `scripts/tests/api-revision-rollout.test.sh` (helper, deploy flow,
the pipeline cutover) and `scripts/tests/deploy-gates-yaml.test.sh` (parameters, no SPA publish on a hold, no
workstation cutover, no SWA token on a command line).
