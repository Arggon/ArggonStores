# Payment-page script inventory (PCI DSS 4.0 6.4.3 / 11.6.1)

**Owner:** ArggonStores Security  
**Issue:** [#980](https://github.com/Arggon/ArggonStores/issues/980)  
**Surfaces covered:**

| Surface | How payment works | Scripts that run on our origin |
|---|---|---|
| **POS Card Payment Brick** | `MercadoPagoPaymentBrick` mounts MP's `cardPayment` Brick iframe via `wwwroot/js/mercadopago.js` | Shell scripts below + dynamic MP SDK |
| **Storefront / My Orders Checkout Pro** | Redirect to an MP `init_point` (`PaymentRedirectValidator`); no MP SDK on our origin | Shell scripts only (no third-party payment script) |

SAQ A posture: PAN/CVV never touch our DOM or servers; card data stays in MP-controlled iframes / Checkout Pro hosted pages.

## Authorization and review

1. **Any change** to payment-page scripts, the MP SDK pin, or CSP `script-src` / `frame-src` / `connect-src` for Mercado Pago **must** update this inventory in the same PR.
2. Security reviews PRs that touch those paths (label `security` / `area:payments`).
3. CI enforces the pin and CSP allowlist via `PaymentPageScriptIntegrityTests` and the existing SWA header smoke in `.github/workflows/ci.yml` (`build-and-test` job, "Assert Static Web App served headers"). A failing test is a merge blocker.
4. Do not add a new third-party script origin without a Security sign-off and an inventory row.
5. **2026-11-12 — `bug-pos-production-mercado-pago-card-brick-blocked-by-csp`:** the Card Brick failed in production because this inventory/CSP only allowed `https://sdk.mercadopago.com`; added `https://http2.mlstatic.com` (Brick bundle/chunks/i18n/logos) and the MP vendor connect/frame origins listed below. `script-src` stays closed and free of `'unsafe-inline'`/`'unsafe-eval'`; Security review is required before merge.

## Authorized scripts (Blazor WASM shell — every page, including payment)

Loaded from `src/blazor/ArggonStores.Web/wwwroot/index.html` (same-origin unless noted).

| Source | Why needed | Owner | Integrity |
|---|---|---|---|
| `js/canonical-host.js` | Canonical host redirect: sends the single SWA default host `lively-rock-0b3899b0f.7.azurestaticapps.net` to the hard-coded `https://arggonstores.com` (path + query + hash only) before Blazor boots. **Client-side only while the deploy switch is on** (step-1 `PUBLIC_ORIGIN` cutover **ON since 2026-11-12**: the meta is `on` in production and the SWA host redirects to the apex); it is **not** an HTTP 301 and does not make the move permanent — redeploying with the empty switch turns it off. The deploy-set meta `arggon-canonical-redirect` is only an on/off switch (`docs/runbooks/public-origin.md`) | DevOps / Security | Same-origin static file under CSP `script-src 'self'` (no inline, no new host); no network access, no DOM/storage reads beyond the switch; behavior pinned by `IndexHtmlCanonicalHostTest` and `scripts/tests/canonical-host.check.js` |
| `js/iconFont.js` | Material symbol font subset loader | Frontend | Same-origin; CSP `script-src 'self'` |
| `_framework/blazor.webassembly.js` | Blazor WASM bootstrap | Frontend (.NET) | Same-origin; CSP `'wasm-unsafe-eval'` required |
| `js/scrollHeader.js` | Public marketing header scroll behavior | Frontend | Same-origin |
| `js/scrollReveal.js` | Public marketing scroll reveal | Frontend | Same-origin |
| `js/mercadopago.js` | POS Brick interop (`MercadoPagoInterop`); loads the SDK only on Brick `init` | Security / Payments | Same-origin wrapper; see MP SDK row |
| `js/receipt-print.js` (module) | POS thermal receipt printing | Frontend | Same-origin ESM |
| `js/date-time.js` (module) | Store-local date/time helpers | Frontend | Same-origin ESM |
| `js/modalDialog.js` (module) | Accessible dialog focus history | Frontend | Same-origin ESM |

**PCI DSS 6.4.3 justification for `js/canonical-host.js`:**
- **Authorized:** added in #1267 under the Security ruling; listed here and in the `AuthorizedIndexScriptPaths` test inventory (any change to the set fails CI).
- **Integrity:** same-origin file deployed with the SPA, served under CSP `script-src 'self'`; target and source host are hard-coded constants, asserted by `IndexHtmlCanonicalHostTest`; `set-canonical-origin.sh` refuses a deploy whose PUBLIC_ORIGIN/SWA host differ from them.
- **Necessity:** browser storage is per origin; without the redirect, sessions, carts and guest order tokens split between the SWA host and `arggonstores.com`, and MP returns on old preferences land on the wrong origin. Removable once the SWA default host has no traffic.

Other `wwwroot/js/*.js` modules may be dynamic-imported by C# on non-payment screens; they are same-origin and covered by CSP `script-src 'self'`. They are not payment scripts.

## Authorized third-party payment script

| Source | Why needed | Owner | Integrity control |
|---|---|---|---|
| `https://sdk.mercadopago.com/js/v2` | Official Mercado Pago JS SDK v2; required to create the Card Payment Brick | Mercado Pago (vendor); pin maintained by Security | **Pinned exact URL** in `mercadopago.js` (`PINNED_SDK_URL` / `MercadoPagoInterop.pinnedSdkUrl`). **SRI not feasible** (floating `/js/v2` URL; MP does not publish an immutable content-hashed asset). Compensating controls: CSP `script-src` allowlists only `https://sdk.mercadopago.com`; loader takes no URL argument and only ever sets `script.src` to the pin (asserted by tests); no `crossorigin` attribute, since without SRI it adds nothing and would make the load depend on MP's `Access-Control-Allow-Origin` header (currently `*`), so add it only together with `integrity=`; SDK fetched only when Brick `init` runs (not on Checkout Pro redirect). |
| `https://http2.mlstatic.com/frontend-assets/op-cho-bricks/**` | MP's asset CDN. The SDK v2 loads the Card Brick bundle (`build/<ver>/components/cardPayment.js` + webpack chunks) as script elements, and fetches the Brick i18n manifest (`build/<ver>/i18n/<locale>/cardPayment/index.json`) and payment-method logos from here. Version/hashes float with the SDK pin; no SRI possible. | Mercado Pago (vendor) | CSP `script-src` allowlists exactly `https://http2.mlstatic.com` (no wildcard), `connect-src` for the JSON, `img-src` for logos. If MP moves the CDN, the Brick fails observably through CSP console violations — update this inventory and `PaymentPageScriptIntegrityTests`. |

### MP iframes and API (not scripts, but CSP-related)

| Directive | Allowlist | Why |
|---|---|---|
| `script-src` | `'self' 'wasm-unsafe-eval' https://sdk.mercadopago.com https://http2.mlstatic.com` | Blazor WASM (`wasm-unsafe-eval`), MP SDK, Card Brick bundle/chunks |
| `frame-src` | `https://*.mercadopago.com`; `https://mercadopago.com` | Brick / Secure Fields iframes hosted by MP. SDK v2 also builds authentication/OTP iframes on the apex `mercadopago.com/op-pay/**`; a `*.mercadopago.com` wildcard does **not** match the apex (verified in Chromium), so the apex is listed explicitly |
| `connect-src` | `'self'`; `https://api.arggonstores.com` (exact first-party API host, canonical); `https://*.azurecontainerapps.io` (transition/rollback wildcard, `task-csp-drop-azurecontainerapps-wildcard`); `https://api.mercadopago.com`; `https://*.mercadopago.com`; `https://http2.mlstatic.com`; `https://api.mercadolibre.com` | SDK talks to MP API from the browser; the SPA's own API and SignalR (SSE + long-polling, no `wss://` today) ride `https:`; Secure Fields bootstrap hosts (`secure-fields.mercadopago.com`, `api-static.mercadopago.com`) fall under the vendor wildcard; Brick manifest/i18n JSON needs the CDN; melidata telemetry `POST /tracks` (`api.mercadolibre.com`) is **not** required for payment — allowlisted only so a dead tracker does not spam the console |
| `img-src` | `https://http2.mlstatic.com` | Card-brand logos rendered by the Card Brick (in addition to `'self' data:`) |

Defined in `wwwroot/staticwebapp.config.json` `globalHeaders.Content-Security-Policy`.

## Tamper / change detection (PCI 11.6.1)

| Control | Where |
|---|---|
| Config-as-code CSP | `staticwebapp.config.json`; asserted by `StaticWebAppConfigTests` and `PaymentPageScriptIntegrityTests` |
| Served-header smoke | `.github/workflows/ci.yml` SWA emulator curl checks CSP includes `https://sdk.mercadopago.com`, `https://http2.mlstatic.com` and `https://*.mercadopago.com` |
| SDK pin + inventory match | `PaymentPageScriptIntegrityTests` asserts `mercadopago.js` pin, CSP allowlist shape (including a closed `script-src` set with no `'unsafe-inline'`), `index.html` script set, and that this inventory file exists |
| CSP `report-uri` / `report-to` | **Not enabled.** SWA has no first-party report collector; adding a sink without ownership would drop reports on the floor. Revisit when a reporting endpoint exists. |

## Residual risk (accepted)

- MP can change the bytes at `/js/v2` without our deploy noticing until Brick behavior breaks or MP publishes a compromise advisory. Mitigations: origin allowlist only (not a bare `https:`), pin exact path, lazy load, SAQ A (card data in MP iframe). Revisit if MP offers a versioned + SRI-capable URL.
- **MP's dynamic inline cookie-sync script is still blocked** (found while fixing `bug-pos-production-mercado-pago-card-brick-blocked-by-csp`, 2026-11-12). On Brick `init`, SDK v2 `POST`s `/v1/devices/widgets` and injects the returned widget as an inline `<script>` (cross-site cookie sync). Its content is built per response: the browser-reported sha256 changed on every page load (`GaKV…`, `fpzP…`, `/QcGB…`, `+UQl…`, `+zax…`, `Biaq…`), so a CSP hash pin cannot work, and a per-request nonce is impossible on static SWA hosting. `'unsafe-inline'` would weaken the whole SPA (POS holds auth tokens) for a third-party widget, so it was **not** added. A Playwright run with the shipped CSP confirms the Brick still renders, mounts the Secure Fields iframes and produces a card token (`formData.token`); the widget only performs cookie sync for MP/ML domains. Revisit only if MP documents the widget as payment-required or decline rates regress — the fix then is a nonce-capable hosting layer/isolated payment frame, not `'unsafe-inline'` on the app document.
