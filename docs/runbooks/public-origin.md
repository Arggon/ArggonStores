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
   redirect. Don't set `PUBLIC_ORIGIN` before step 2 is Ready. If `api.arggonstores.com` is
   already bound in the portal, this deploy **removes** that binding unless step 2's variables
   are set in the same deploy (see the binding-loss rule below; the deploy now refuses this).
5. Smoke from the apex (login, catalog, a checkout) and from the SWA host (it must land on the
   apex with the same path), then announce, including the one-time re-login.
6. Keep the SWA origin allowed in CORS until the apex has been stable for 1–2 weeks (requests
   already in flight, MP returns on old preferences).
7. **After go-live cleanup (PM tracks it):** remove the legacy SWA default origin from CORS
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
(HTTP/CNAME validation against the app). `api` runs with `MinReplicas = 0`; watch the **first
renewal** (about 6 months after issuance; portal → environment → Certificates shows the expiry)
and confirm it succeeds while the app is scaled to zero. Fallback if renewal fails: set
`MinReplicas = 1` on `api` in the AppHost (small always-on cost) and redeploy.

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

Optional, off by default, and set **per run** (never in the variable group): two queue-time
parameters of the manual master run, mapped on `deployProd` as `API_REVISION_ROLLOUT` and
`API_TRAFFIC_SHIFT`.

| Parameter | Default | Effect |
|---|---|---|
| `apiRevisionRollout` | `off` | `off` = today's behavior (Single revision mode, 100% to the new revision at once). `labeled` = the new `api` revision lands at 0% traffic behind label `rel`, is smoked on its label URL, and the run **stops there**: the previous revision keeps 100%. |
| `apiTrafficShift` | `false` | Only with `labeled` (otherwise the deploy stops before anything changes). After the label smokes pass, shift 100% to the new revision (steps 5-6 below) in the same run. |

Release Day C uses `labeled` with `apiTrafficShift=false`: the deploy holds at 0%, the cutover
waits for its own go/no-go, then runs as described in **Cutover** below. Any other
`API_REVISION_ROLLOUT` / `API_TRAFFIC_SHIFT` value stops the deploy before anything changes.

How it works (`deploy-prod.sh` + `scripts/deploy/api-revision-rollout.sh`):

1. **Before migrations (read-only):** the binding guard runs as always, then
   `api-revision-rollout.sh current` reads the one active revision at 100%
   (`az containerapp revision list ... trafficWeight==100`). Zero or several = stop.
2. **`aspire deploy`** gets `Parameters__api-previous-revision=<that revision>`. The AppHost then
   publishes `activeRevisionsMode: 'Multiple'` and
   `traffic: [{revisionName: <prev>, weight: 100}, {latestRevision: true, weight: 0, label: 'rel'}]`.
   Only the revision mode and the traffic list change: `external`, the target port and
   `customDomains` (api.arggonstores.com) are declared exactly as before, so the binding stays.
   Without the parameter the Bicep has no traffic block and Single mode.
3. **After deploy:** the hostname list must still show the custom domain (when set); the new
   revision must be ready and Healthy; `api-revision-rollout.sh label` checks the split is
   previous=100 / new=0 and puts `rel` on the new revision (`az containerapp revision label add`
   only if it's missing). A new revision that already has traffic stops the deploy, unsmoked.
4. **Label smokes:** health, CORS preflight, admin register, login, logged-in read, 401, HSTS,
   `ready-mp`, OAuth callback and unsigned webhook run against
   `https://api---rel.ashypebble-004eaa31.brazilsouth.azurecontainerapps.io` (three dashes). Any
   failure exits non-zero with the previous revision still at 100%: nothing to roll back.
5. **Hold or shift.** Without `apiTrafficShift` the run prints
   `HOLDING at 0% (<new> at 0% behind label rel, <prev> keeps 100%)` and the exact cutover command,
   and goes on (custom-domain checks, POS publish) with traffic unchanged. With it:
   `az containerapp ingress traffic set --label-weight rel=100 --revision-weight <prev>=0`,
   verified on both revisions.
6. **Public hosts after the shift** (`apiTrafficShift` only; after a manual cutover, run them by hand): health on the FQDN, the revision check, CORS on the FQDN
   and the custom domain, OAuth callback and webhook on the FQDN, the hostname list again, then the
   existing custom-domain checks. MercadoPago OAuth callbacks and webhooks always reach the
   revision with 100% (never the label), so they are only proven on the new code here. A failure
   here exits non-zero and prints the rollback command.

`DRY_RUN=1` runs step 1 and prints the plan; it never changes the revision mode, traffic or
labels. Ingress is never disabled (that would drop `customDomains`), and no revision is
deactivated, so the previous revision stays active at 0% after the shift.

**Cutover after a hold** (after go/no-go #2, Gonzalo's OK, from the repo root under an az login
that can change the `api` ingress):
```bash
AZURE_RESOURCE_GROUP=ArggonStoresProd scripts/deploy/api-revision-rollout.sh shift <new> <prev>
```
It sets `rel`=100 / `<prev>`=0 and verifies both weights (on failure it prints the restore
command). Then repeat step 6 on the public hosts: `/health/ready` and `/health/live` on the FQDN
and api.arggonstores.com, CORS preflight from both origins, OAuth callback (302), unsigned webhook
rejected, and `az containerapp hostname list` still showing the custom domain.

**Rollback after the shift** (previous revision still active, so no mode change is needed):
```bash
az containerapp ingress traffic set -g ArggonStoresProd -n api --revision-weight <prev>=100 <new>=0
az containerapp ingress traffic show -g ArggonStoresProd -n api -o table   # confirm <prev> = 100
```
The deploy log prints both revision names (`Traffic shifted: <new>=100%, <prev>=0% (rollback: ...)`).
Then check `/health/ready` and the login smoke on the FQDN and api.arggonstores.com. Same schema
caveat as any revision rollback (prod-deploy-strategy.md §8): the previous image must work with the
migrations already applied. A later run with `apiRevisionRollout=off` makes that
deploy Single mode, and ACA deactivates the older revisions.

Checks: tests in `scripts/tests/apply-migrations.test.sh` (script side, apex gate,
`set-canonical-origin.sh`, and `canonical-host.js` behavior via node when installed),
`tests/ArggonStores.Web.Tests/IndexHtmlCanonicalHostTest.cs` (placeholder off by default, script
first and synchronous),
`tests/ArggonStores.E2E.Tests/AppHostPublishCorsOriginsTests.cs` (published bicep) and
`MercadoPagoOAuthStateTests` (two allowed origins at runtime); step 2:
`AppHostPublishApiCustomDomainTests`, `SubdomainMiddlewareTests`, the CSP test in
`PaymentPageScriptIntegrityTests` and the API_CUSTOM_DOMAIN / binding guard / API_PUBLIC_HOST
cases in the apply-migrations harness; zero-percent rollout:
`AppHostPublishApiZeroPercentRolloutTests` and `scripts/tests/api-revision-rollout.test.sh`.
