---
type: task
status: in_progress
id: task-unified-login-and-marketplace-header
title: "Unified login (single page for all roles) + marketplace header shows 'entrar al POS' when signed in (reqs 3+4)"
assignee: Arggon
branch: feat/task-unified-login-and-marketplace-header
parent: commerce-capabilities-per-store-unified-auth-ux
labels: [blazor, ux, auth]
created: "2026-09-19"
updated: "2026-09-19"
claimed_at: "2026-09-19T20:03:38.710Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-unified-login-and-marketplace-header
---


<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/commerce-capabilities-per-store-unified-auth-ux/task-unified-login-and-marketplace-header.md
  Leaves live only under a story. id is the filename stem: task-unified-login-and-marketplace-header.
  CLI `arggon create task unified-login-and-marketplace-header` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Unified login (single page for all roles) + marketplace header shows 'entrar al POS' when signed in (reqs 3+4)

## Context

The app had two separate sign-in experiences: `/login` (POS staff: username + password against `POST /api/auth/login`, session in `AuthState`) and `/account/login` (customers: email + password via `CustomerAuthGate` against `POST /api/account/login`, session in `CustomerSessionState`). Visitors had to know which kind of account they held, and the public header's "Iniciar Sesión" link sent shoppers to the staff page. Meanwhile a signed-in POS worker browsing `/marketplace` still saw "Iniciar Sesión" as if anonymous (R3+R4).

Behavioral spec: `docs/specs/spec-unified-login-marketplace-header-140.md` (includes the design decision: one page orchestrating both identity backends with input-shape attempt ordering — backends NOT merged; identity stores stay separate per `spec-customer-session-044`).

## Acceptance

- [x] Single `/login` page signs in any role: staff attempt (identifier without `@`) or customer attempt (identifier with `@`) runs first, the other backend is tried on invalid credentials; a `429` stops the fallback and surfaces the rate-limit message
- [x] Staff sign-in adopts `AuthState` and lands on the POS home; customer sign-in adopts `CustomerSessionState` and lands on `/marketplace` or a local `returnUrl` (absolute `returnUrl` values are ignored — open-redirect guard)
- [x] Legacy `/account/login` redirects to `/login` preserving the query string: client-side (SPA + local dev) and 301 at the edge (`staticwebapp.config.json`)
- [x] Public header/drawer/footer are contextual: staff session → "Entrar al POS" (href `/`); else customer session → name + Mi perfil + Cerrar sesión; else "Iniciar Sesión"; staff precedence when both sessions exist; late restoration flips the header without reload
- [x] Session containers stay isolated; `AuthState.InitializeAsync` no longer navigates (state containers don't navigate), making the public-page bootstrap side-effect free for guests
- [x] bUnit: 12 new unified-login tests, 5 new header tests, SWA-config 301 test; full `ArggonStores.Web.Tests` suite green (1428/1428)
- [x] Smoke (Playwright, stack from this worktree, admin/admin123 + UI-registered customer): all 9 checks green — anon header, unified staff login → POS, "Entrar al POS" on /marketplace, legacy redirect, customer register, customer login with honored returnUrl, customer chip, cross-context isolation

## Notes

- Found during smoke: the API's per-IP `Login` rate-limit window (5/15 min) is shared by both login endpoints, so repeated smoke passes need a stack restart or a wait — the unified page correctly surfaces the 429 and stops (no second backend spend).
- Smoke ran on temporary local ports (5100/8088) because a sibling worktree's stack occupied :5000/:8080; the port overrides were reverted before commit (tree is clean of them).

### 2026-09-19 @Arggon
Implementation complete on feat/task-unified-login-and-marketplace-header — ready for coordinator review (not merged, status untouched).

DESIGN DECISION (spec docs/specs/spec-unified-login-marketplace-header-140.md): 'unified' = ONE page orchestrating the two existing identity backends, NOT merged backends. Staff (Users.Username) and customers (Customers.Email) have no cross-store uniqueness; a given identifier+password is normally valid in at most one store. Attempt order heuristic: identifier with '@' -> customer backend first, otherwise staff first (correctness never depends on it — the other backend is tried on 401). Rationale: both endpoints share the per-IP Login rate-limit partition (5/15min), so the ordering saves wasted attempts; 429 stops the fallback. Tabs/selector rejected (users must classify themselves); alias-only rejected (doesn't deliver one sign-in). Legacy /account/login -> /login via client redirect (query preserved) + 301 edge rule in staticwebapp.config.json.

R3: PublicLayout header/drawer/footer now reflect the active session — staff -> 'Entrar al POS' (href /), else customer -> name/Mi perfil/Cerrar sesion, else 'Iniciar Sesión'; staff precedence when both sessions exist; both OnChange events subscribed so late restoration flips without reload. Enabler: AuthState.InitializeAsync no longer navigates on stale refresh (state containers must not navigate; PosLayout/ManagerLayout already had their own guards) — making it safe for public pages to bootstrap the staff session (covers hard reload on /marketplace).

TESTS: bUnit 12 unified-login + 5 header-contextual + SWA 301 tests; existing PublicLayout/AuthState tests migrated mechanically. Full Web suite 1428/1428 green (one debounce test flaked under sibling-agent CPU load, green in isolation + full rerun). SMoke (Playwright, stack from this worktree, admin/admin123 + UI-registered customer): 9/9 checks — anon header, unified staff login -> POS, 'Entrar al POS' on /marketplace, legacy redirect w/ query, customer register, customer login honoring returnUrl, identity chip, cross-context isolation. Note: smoke ran on temporary local ports (5100/8088) because a sibling worktree's stack held :5000/:8080; port overrides reverted before commit. PR: see link on the branch.

### 2026-09-19 @Arggon
Fix pushed for the PR #479 review gap (customer restore on public pages): PublicLayout.OnInitializedAsync now bootstraps BOTH session containers one-shot (idempotent guards make it a no-op where gate/catalog/POS layouts bootstrap them too). Confirmed root cause: /marketplace renders neither gate nor catalog, so CustomerSession.InitializeAsync was never called on header-only public pages — the pre-existing 'restores asynchronously on boot' comment in PublicLayout was only true on gated pages; my smoke missed it because it reached /marketplace via SPA navigation (in-memory session), not hard reload. Fix verified E2E on a fresh stack (single pass, per rate-limit guidance): register via UI -> FULL navigation to /marketplace -> header shows the customer menu (chip + Mi perfil, no 'Iniciar Sesión'); guest context stays anonymous. bUnit: boot restores both containers exactly once + customer-restore-during-boot flips header (mirror of the staff flip). Full Web suite 1430/1430. Rate limit verified as requested: customer refresh POST /api/account/refresh IS tagged with the shared per-IP Login partition (5/15min) — so a boot restore spends 1 permit; this is the pre-existing per-boot cost of the storefront catalog bootstrapper, now uniform across public pages (documented in the spec as an API-side follow-up candidate, not changed here). Staff hard reload already verified by reviewer; smoke budget kept to register+restore (no login attempts).
### 2026-09-19 @Arggon
Requisitos originales del producto (2026-09-19): (R3) 'cuando se esta logeado en una tienda y luego moverme dentro de /marketplace no deberia aparecer la opcion de iniciar sesion sino la de entrar al pos.' (R4) 'el inicio de sesion debe estar unificado para clientes, administrador, vendedor o cualquier rol. Actualmente hay dos login separados uno en /login y otro en /account/login.'

### 2026-09-19 @Arggon
Review verdict (coordinator): APPROVED tras rework. PR #479 — decision de backends separados con analisis de colision y presupuesto de rate-limit ejemplares; heuristica @ con fallback correcto (la correccion no depende de la heuristica); 301 dual + redirect cliente; open-redirect guard. GAP del primer review corregido: PublicLayout ahora bootstrapea AMBOS contenedores (restore one-shot idempotente), cubriendo hard-reload de paginas publicas sin gate — re-verificado por mi con el repro exacto (registro → FULL nav a /marketplace → menu de cuenta, sin link de login; anonimo intacto). Hallazgo del refresh en particion Login documentado como follow-up API-side en la spec. Suite 1430/1430 + 2 tests nuevos del flip. Requisitos R3+R4 del producto cumplidos. Mergeado en dev.
