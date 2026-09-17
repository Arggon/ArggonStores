---
type: task
status: in_progress
id: task-define-price-resolver-semantics-for-unscoped-requests
title: Define price resolver semantics for unscoped requests
assignee: Arggon
branch: feat/task-define-price-resolver-semantics-for-unscoped-requests
parent: story-imported-issues
labels: [api]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T18:18:12.115Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-define-price-resolver-semantics-for-unscoped-requests
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-define-price-resolver-semantics-for-unscoped-requests.md
  Leaves live only under a story. id is the filename stem: task-define-price-resolver-semantics-for-unscoped-requests.
  CLI `arggon create task define-price-resolver-semantics-for-unscoped-requests` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Define price resolver semantics for unscoped requests

## Context

PR #122 review surfaced that `StoreProductPriceResolver.GetPriceAsync`/`GetPricesAsync` return `0` for requests without a `storeId`, and that with multiple matching price rows the value of an arbitrary row is returned (no max/min/base rule). The unscoped route is not exposed over HTTP today (`StorefrontController` requires a store subdomain). DECISION (product): document the current contract; real unscoped semantics are defined only if marketplace-without-store becomes a feature.

## Acceptance

- [x] Contract documented in the resolver XML docs (`StoreProductPriceResolver.GetPriceAsync`/`GetPricesAsync`): scoped = store's `StoreProductPrice` (0 when unset); unscoped = NOT supported (always 0, no DB read); arbitrary-row caveat; marketplace caveat (define max/min/base semantics before exposing a store-less surface).
- [x] Contract note added to the owning spec `docs/specs/spec-store-price-only-111.md` (`arggon spec validate` green).
- [x] Unscoped behavior pinned by tests: pre-existing `GetPriceAsync_WithoutStore_ReturnsZero` (PR-era coverage) plus new `GetPricesAsync_WithoutStore_ReturnsZeros` (unscoped batch maps every id to 0 even when a price exists at a store). Verify: `dotnet test tests/ArggonStores.Api.Tests`.
- [x] Build and test suite green: `dotnet build` and `dotnet test tests/ArggonStores.Api.Tests` (Docker running for Testcontainers).
- [x] `arggon validate --json` ok before each commit.

## Notes

### 2026-09-16 @Arggon
Origen: review de PR #122 (bug-pagination-underfills-pages-with-price-filter). StoreProductPriceResolver.GetPriceAsync/GetPricesAsync devuelven 0 para requests sin storeId, y con múltiples filas de precio por producto devuelven el valor de una fila arbitraria (no el máximo ni el menor). Hoy la ruta unscoped no se expone por HTTP (StorefrontController exige subdominio), así que el DTO muestra Price 0 solo en uso interno/test. Antes de exponer marketplace sin tienda: definir semántica (cualquier precio configurado → cuál: max, min, o precio base de producto) + test.

### 2026-09-17 @Arggon
DECISION (producto, via coordinator): opcion (a) - documentar el contrato actual (unscoped no soportado: Price 0, fila arbitraria) en el resolver; la semantica real (max/min/base) se definira recien si marketplace sin tienda se convierte en feature.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #199: contract docs en ambos metodos con las nuances correctas - el indice unico (StoreId, ProductId) hace imposible la fila arbitraria HOY (el hazard vive en el FirstOrDefault sin orden si el indice se eliminara, y GetPricesAsync lanzaria en duplicados en vez de elegir); nota en spec-store-price-only-111; test nuevo pinnando GetPricesAsync unscoped -> zeros. 1063/1063. Hallazgo menor: nombres de tests WithoutStorePrice (scoped sin fila) vs WithoutStore (unscoped) confusos - candidata a rename en pasada de higiene.
