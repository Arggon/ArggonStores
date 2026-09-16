---
type: bug
status: in_progress
id: bug-issue-27
title: "issue #27: Storefront: lookup de producto para re-pricing del Undo devuelve 404 sin subdominio de tienda"
assignee: Arggon
branch: fix/bug-issue-27
parent: story-imported-issues
labels: [bug]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T15:44:36.130Z"
issue: 27
worktree_path: /home/arggon/Projects/ArggonStores-am-bug-issue-27
---
## Problema
Al restaurar una línea con Undo, el re-pricing llama `GET /api/storefront/products/{id}` sin el parámetro de subdominio de la tienda y obtiene 404 (3 reintentos observados en smoke test). El fallback al snapshot de precio/cantidad salva el flujo, pero el cliente pierde el precio/stock actualizado del servidor.

## Pasos para reproducir
1. Storefront en `/{store}`, agregar producto, eliminar línea.
2. Click en 'Deshacer'.
3. Observar en red: `GET /api/storefront/products/{id}` → 404; el restore termina usando valores del snapshot.

## Resultado esperado
El lookup de producto durante el restore debe resolverse en el contexto de la tienda (subdominio) como el resto de llamadas storefront.

## Contexto
Detectado en el smoke test del PR #389 (issue #293). Relacionado con #305 (semántica unknown-store en GET storefront).

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #27

## Acceptance
- [x] The undo/restore re-pricing lookup sends the storefront store context (`?subdomain=`) on `GET /api/storefront/products/{id}`, matching the API contract of every other storefront call.
- [x] `StorefrontCartState.UndoRemoveCoreAsync` passes the active `_subdomain` to `GetStorefrontProductAsync`.
- [x] Query cache key for the single-product lookup is namespaced per subdomain (`storefront:product:{subdomain}:{id}`).
- [x] bUnit regression test verifies the lookup is called with the active store subdomain (`UndoRemoveAsync_CatalogResolvesProduct_RestoresWithFreshPriceAndStock`).
- [x] `dotnet build`, `dotnet test tests/ArggonStores.Web.Tests` (818 passed) and `dotnet format --verify-no-changes` all green.

### 2026-09-16 @Arggon
Verdict (code review, lead architect): **APPROVED**. Diff mínimo y correcto: la raíz era que `GetStorefrontProductAsync` era la única llamada storefront sin `?subdomain=` (la API la resuelve vía `ResolveRequiredStoreAsync` → unknown-store 404). Revisé los call sites: el undo era el único consumidor en producción. El cache key por subdominio corrige de paso un problema multi-tenant (key compartida entre tiendas). Regression test con Verify(subdomain: "test-store", Times.Once). Gates: build ok, 818 Web.Tests ok, format ok. Merge del PR #85.
