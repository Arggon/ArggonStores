---
type: bug
status: in_progress
id: bug-customer-session-lacks-mid-session-token-renewal
title: Customer session lacks mid-session token renewal
assignee: Arggon
branch: fix/bug-customer-session-lacks-mid-session-token-renewal
parent: story-arggon-adoption
labels: [reliability]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T21:17:21.190Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-bug-customer-session-lacks-mid-session-token-renewal
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/bug-customer-session-lacks-mid-session-token-renewal.md
  Leaves live only under a story. id is the filename stem: bug-customer-session-lacks-mid-session-token-renewal.
  CLI `arggon create bug customer-session-lacks-mid-session-token-renewal` adds the bug- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Customer session lacks mid-session token renewal

## Context

`CustomerHttpService` had no 401 interception and no mid-session renewal: the access JWT was only renewed at page load (`CustomerSessionState.InitializeAsync`), so an expired access token left the shopper stuck until reload. Gap vs the staff silent-refresh contract of `spec-session-persistence-100`.

## Acceptance

- [x] 401 on any authenticated customer call (`CustomerHttpService.SendAsync`) triggers a silent refresh via `POST /api/account/refresh` (cookie + CSRF transport) and retries the original request once with the renewed token — single shared entry point (`CustomerSessionState.TrySilentRefreshAsync`), consumed by `AddressService` and `CustomerAccountClient`
- [x] Single-flight: concurrent 401s share exactly one HTTP refresh; callers waiting on the lock re-validate post-lock and are retried without a second refresh
- [x] Guest 401s (no held access token) are never intercepted, and the refresh/antiforgery endpoints themselves are excluded from interception (no recursion)
- [x] Refresh failure (or 401 on the retried request) transitions `CustomerSessionState.SignOut()` to the guest state with `OnChange` raised — no stuck session, no redirect/toast loops; the 401 surfaces through the normal `CustomerApiException` path
- [x] Reactive 401 repair only (matches the staff pattern's silent-401 core; proactive 75%-lifetime timer intentionally not added for customers — see PR body)
- [x] `dotnet build` green; `dotnet test tests/ArggonStores.Web.Tests` 851/851 passed (new `CustomerSilentRefreshTests` covering retry-once, single-flight, failure→sign-out, guest non-interception)

## Notes

### 2026-09-16 @Arggon
Origen: ola W01 (PR #90). `spec-customer-session-044`: `CustomerHttpService` no tiene interceptor de 401 ni renewal proactivo — solo se renueva al cargar la página (`CustomerSessionState.InitializeAsync`). Un JWT de acceso expirado a mitad de sesión deja al cliente trabado hasta recargar. Especifica el gap vs el contrato de silent-refresh que sí tiene el staff (spec-session-persistence-100).

### 2026-09-16 @Arggon
Review verdict (coordinator): APPROVED. PR #113: renovación reactiva (401 → single-flight TrySilentRefreshAsync → retry único con CSRF re-resuelto; fallo → SignOut a estado invitado sin loops). Elección reactiva-vs-proactiva justificada (credencial durable es la cookie; el timer proactivo puede Added later sin tocar callers). Hooks virtuales en el pipeline base; 401 de invitado y endpoints de sesión excluidos. 851/851.
