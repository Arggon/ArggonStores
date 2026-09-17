---
type: task
status: in_progress
id: task-storefront-getcartasync-sin-subdominio
title: "Storefront: GetCartAsync sin subdominio"
assignee: Arggon
branch: feat/task-storefront-getcartasync-sin-subdominio
parent: story-imported-issues
labels: []
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T00:48:24.299Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-storefront-getcartasync-sin-subdominio
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-storefront-getcartasync-sin-subdominio.md
  Leaves live only under a story. id is the filename stem: task-storefront-getcartasync-sin-subdominio.
  CLI `arggon create task storefront-getcartasync-sin-subdominio` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Storefront: GetCartAsync sin subdominio

## Context

`StorefrontService.GetCartAsync` was the only storefront call that did not thread `?subdomain=` while the API `GetCartById` requires it (`ResolveRequiredStoreAsync` 400s on a missing subdomain). Unified the pattern at the client-service layer.

## Acceptance

- [x] `IStorefrontService.GetCartAsync` / `StorefrontService.GetCartAsync` accept an optional `subdomain` and append `?subdomain=` (URL-escaped) to `/api/storefront/carts/{id}` when non-empty, matching `CreateOrUpdateCartAsync`/`DeleteCartAsync`.
- [x] Cache key `QueryKeys.Cart(cartId, subdomain)` is subdomain-scoped (escaped) so a cached read for store A never serves store B; legacy key shape preserved for null/empty subdomain; `DeleteCartAsync` invalidates the same scoped key.
- [x] Unit coverage added (`StorefrontServiceCartSubdomainTests`): subdomain sent / omitted, per-subdomain cache isolation, scoped delete invalidation, `QueryKeys.Cart` escaping + legacy shape.
- [x] `dotnet build` at root: 0 errors; full `tests/ArggonStores.Web.Tests` suite: 950/950 green.
- [ ] FOLLOW-UP (blocked by wave coordination — `StorefrontCartState.cs` is owned by another item this wave): the single call site `TryReadServerCartAsync` in `src/blazor/ArggonStores.Web/Services/StorefrontCartState.cs` must pass `_subdomain`: `_storefrontService.GetCartAsync(_currentCartId.Value, _subdomain)`. Until then the read still reaches the API without a subdomain (400 → tolerated fallback to the stale snapshot, same as before this change).

## Notes

### 2026-09-16 @Arggon
Origen: code review de bug-issue-27 (PR #85). `StorefrontService.GetCartAsync` (usado por la resolución de conflictos vía `TryReadServerCartAsync`) tampoco envía `?subdomain=`, mientras el controller `GetCartById` declara `[FromQuery] string subdomain`. Funciona hoy porque el lookup por cart-id tolera el fallo, pero es inconsistente con el contrato del resto de las llamadas storefront (ver spec-storefront-unknown-store-contract-126). Unificar el patrón y agregar cobertura bUnit.

### 2026-09-17 @Arggon
DRAFT PR #139 opened against dev. Client-service layer fixed: GetCartAsync threads ?subdomain=, cache key scoped per subdomain, DeleteCartAsync invalidates scoped key; 950/950 Web.Tests green. FINDING for coordinator: the one-line call-site update in StorefrontCartState.TryReadServerCartAsync (pass _subdomain to GetCartAsync) was intentionally left out because StorefrontCartState.cs is owned by another item this wave — it is recorded as an unchecked follow-up in the item's Acceptance section. Until that line lands, the conflict-adoption read still hits the API without a subdomain (400, tolerated fallback), unchanged behavior.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED y cerrado completo. PR #139: subdominio thread-eado en GetCartAsync (paridad con create/delete), cache key scoped por subdominio + escape en QueryKeys, invalidación de delete alineada; sin tocar StorefrontCartState por coordinación. El coordinator aplicó el one-liner especificado por el agente en el call site de TryReadServerCartAsync (línea 966: GetCartAsync(id, _subdomain)) tras fusionar #141 — StorefrontCartStateTest 84/84 verdes con el fix. Antes de esto el GET por cart-id 400eaba siempre y caía al snapshot stale (nunca fue una lectura funcional).
