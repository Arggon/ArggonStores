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
