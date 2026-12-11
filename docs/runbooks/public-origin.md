# Public origin: serving the storefront on arggonstores.com

The Compose stack serves the storefront/POS web on `https://arggonstores.com` and the API on
`https://api.arggonstores.com` (the Caddy edge terminates TLS and routes the hosts; see
`docs/runbooks/deploy-stack.md` and ADR 0019). This runbook keeps the record of how the public
origin moved to the apex and what still guards it.

## Current state

| Area | State |
|---|---|
| **API origin** | `https://api.arggonstores.com`. The SPA `ApiBaseUrl`, the `notification_url` of new payments and the default OAuth callback use it. The ACA-era managed certificate is gone with the Container Apps retirement; the Caddy edge issues and renews the certificate (ACME). |
| **Apex cutover** | **DONE (2026-11-12).** `PUBLIC_ORIGIN=https://arggonstores.com` is the compose `PUBLIC_ORIGIN` variable; the API echoes `Access-Control-Allow-Origin: https://arggonstores.com`; the storefront base URL is the apex. |
| **Transition allowances** | **REMOVED.** The legacy Static Web Apps default origin left CORS and `https://*.azurecontainerapps.io` left the CSP `connect-src`/`img-src` together with the Container Apps retirement; the served headers fixture and the nginx template carry neither. Keep the MercadoPago Card Brick CSP origins added on 2026-11-12. |
| **MercadoPago panel webhook URL** | **VERIFIED (2026-11-13).** Panel production URL is `https://api.arggonstores.com/api/webhooks/mercadopago`; a real delivery for payment `189431106302` was signature-accepted and stored at 2026-11-13 15:53Z, and unsigned POSTs still get `503` as expected. |
| **`www.arggonstores.com` and `http://`** | Live **301** redirects to the apex at the edge (Cloudflare; path + query preserved). |
| **Legacy host redirect** | **DORMANT.** The client-side redirect (`js/canonical-host.js`) ships with its switch **off** and nothing in the compose stack turns it on. The Static Web Apps default host it used to redirect from is retired with the SWA app itself. |

### Execution log (history)

| Step | State | Evidence |
|---|---|---|
| API custom domain `api.arggonstores.com` | **DONE** (2026-11-11) | Bound with its managed certificate on Container App `api`; Azure DevOps cutover run **1575**. |
| Apex `PUBLIC_ORIGIN` cutover | **DONE** (2026-11-12) | Azure DevOps manual master deploy **1619** (master `b42214c9`); the apex storefront rendered and `/health/ready` was 200. |
| MercadoPago panel webhook | **VERIFIED** (2026-11-13) | Real delivery `189431106302` signature-accepted and stored; unsigned POST rejected (503). |
| SEO/PWA assets | **DONE + LIVE** (2026-11-13) | Hotfix PR #1334 → master `29936182a`; live `robots.txt`=`text/plain`, `sitemap.xml`=`text/xml`, `icon-512.png`/`og-image.png`=`image/png`, `lang=es-AR` + canonical/OG. |
| Transition allowances removed | **DONE** (2026-11-25 window) | The SWA origin left CORS after the stability window and the `azurecontainerapps` wildcard left the CSP with the Compose retirement (ADR 0019). |
| Hosting moved to Docker Compose | **DONE** (ADR 0019) | `deploy.yml` + `scripts/deploy/stack.sh` replaced Azure Container Apps and Static Web Apps; the zero-percent revision rollout and the SWA publish were retired with them. |

## Where the origins are wired now

| Input | Where | Effect |
|---|---|---|
| `PUBLIC_ORIGIN` / `PUBLIC_API_ORIGIN` (and the `STAGED_*` pair) | repository variables of `deploy.yml`, forwarded to `scripts/deploy/release.sh` | the smoke and the poller probe exactly these hosts |
| `POS_ORIGIN` | `app.env` on the host (`scripts/deploy/app-env.sh`), consumed by the AppHost in non-Development as `Parameters:pos-origin` | becomes `Cors__AllowedOrigins__0`, `PosSettings__StorefrontBaseUrl` and the MercadoPago OAuth success/failure redirect URIs (`<origin>/inventory/store-settings`) |
| `CORS_ADDITIONAL_ORIGINS` | `app.env`, consumed as `Parameters:cors-additional-origins` | each entry becomes `Cors__AllowedOrigins__1..N` |

The API's CORS policy, the MercadoPago OAuth start Origin/Referer gate and the preapproval origin
check all read the whole `Cors:AllowedOrigins` array. The API re-validates it at startup
(`CorsOriginOptionsValidator`, ValidateOnStart, production-like environments): an entry that isn't
exactly `https://host[:port]` aborts startup with the offending index, and the AppHost rejects an
invalid `cors-additional-origins` entry before the app model is built.

Not changed by the origin wiring: the MercadoPago OAuth **callback** (`MERCADOPAGO_REDIRECT_URI`,
an API URL). The OAuth `__Host-` nonce cookie is set on the host the SPA starts the flow on, so
the callback must stay on the public API host.

### Canonical host redirect

Browser storage is per origin, so two live hosts would split sessions, carts and guest order
tokens. `js/canonical-host.js` is a static same-origin file (CSP `script-src 'self'`, no inline,
no new host) that hard-codes the target `https://arggonstores.com`, appends only
`pathname + search + hash` and does nothing else. It is in the payment-page script inventory with
a PCI DSS 6.4.3 justification. `wwwroot/index.html` ships
`<meta name="arggon-canonical-redirect" content="" />` (empty = off) and loads the script
synchronously, first in `<head>`, before Blazor boots. The meta is **only an on/off switch**: any
value is ignored except as "on", and it is never a URL. Since the Static Web Apps retirement the
script compares `window.location.origin` against the canonical origin, so it redirects any
non-canonical host the switch is turned on for and never loops on the apex. Nothing in the
compose stack turns the switch on; moving to another domain is a code change with Security
review.

**One-time effect, if the switch is ever turned on (announce it):** everything the SPA keeps in
the old origin's `localStorage` stays behind: staff/POS and customer sessions (one re-login),
carts in progress, and guest order tokens (`order_token_<orderId>`) — a buyer whose MercadoPago
return lands after the switch gets the neutral "No encontramos este pedido" view with links to
the store and to Mis pedidos. The payment itself is not affected: the MP webhook updates the
order server-side.

## The self-signup gate on deploy surfaces

Security #1299 P2-2 / Legal condition 3 still applies: no deploy surface may set or toggle
`MerchantAgreement__Published` (or the retired `MerchantAgreement__SelfSignupEnabled` key), in
any letter case, and provisioning must never use public self-signup
(`POST /api/stores/register`). The scan runs in `scripts/tests/deploy-gates-yaml.test.sh` over
`scripts/deploy`, `.github/workflows`, the AppHost and `infra/`, and in
`SelfSignupGateConfigTests` over the same surfaces; the release smoke exercises the login and
`/api/stores/agreement-versions` (`selfSignupOpen` false) instead of any gate key.

## What was retired with the Azure hosting

Azure Container Apps, Azure Static Web Apps and Azure DevOps (pipeline `azure-pipelines.yml`,
the self-hosted agent, the service connection and the variable group) were retired in favour of
the Compose stack. Gone with them: `deploy-prod.sh`, `publish-spa.sh`, `set-canonical-origin.sh`,
`api-revision-rollout.sh` and the zero-percent rollout it drove, the ACA custom-domain binding
guard, the `aspire deploy` publish mode, the SWA emulator CI step and
`staticwebapp.config.json` (the served headers now live in the nginx templates, pinned by
`tests/ArggonStores.Web.Tests/Fixtures/web-served-headers.json` and the parity tests). The
procedure for production changes is `docs/runbooks/deploy-stack.md`.
