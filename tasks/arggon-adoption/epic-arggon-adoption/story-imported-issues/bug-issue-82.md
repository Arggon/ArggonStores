---
type: bug
status: in_progress
id: bug-issue-82
title: "issue #82: API: clamp superior de page/pageSize en paginación (overflow en Skip) y rate limit para storefront products"
assignee: Arggon
branch: fix/bug-issue-82
parent: story-imported-issues
labels: [bug, api, security]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T20:54:47.368Z"
issue: 82
worktree_path: /home/arggon/Projects/ArggonStores-am-bug-issue-82
---
Follow-up de #268 (PR #307), hallazgo de code review de seguridad (Medium).

`GET /api/storefront/products` es anónimo y `page`/`pageSize` no tienen cota superior en servidor:

- `Pagination.Normalize` (`src/api/ArggonStores.Application/Common/Pagination.cs:23`) pone floor en 1 pero sin máximo
- `StorefrontProductRepository.cs:49`: `Skip((page - 1) * pageSize)` — `page=2147483647&pageSize=100` desborda `int` a offset negativo → error de Postgres → 500
- El endpoint no tiene `[EnableRateLimiting]` (a diferencia de `POST carts`, `StorefrontController.cs:156`)

Propuesta:
1. Clamp superior de `page` en `Pagination.Normalize` (p. ej. 10_000) y calcular el offset en `long` / con clamp
2. Evaluar rate limiting para el endpoint de productos de storefront
3. El cliente ya clampea, pero URLs compartidas manipuladas llegan directo a la API

Relacionado: #305 (rate limiting de categorías).

## Acceptance

- [x] `Pagination.Normalize` clamps `page` to `1..Pagination.MaxPage` (`MaxPage = 10_000`); `pageSize` keeps its existing `1..100` bound.
- [x] SKIP offsets are computed overflow-safely via new `Pagination.ToSkip` (long math + clamp); applied to all repository `Skip` call sites (StorefrontProductRepository, ProductRepository, OrderRepository, StoreProductRepository, CashShiftRepository, SaleRepository, MarketplaceSearchRepository).
- [x] `page=2147483647&pageSize=100` on `GET /api/storefront/products` returns 200 with `page=10000` and empty items (integration test) — no 500.
- [x] Rate limiting: already satisfied by merged task-issue-9/39/6 work — the action carries `[EnableRateLimiting("PublicReadPolicy")]` (100 req/60s sliding window per IP) and is covered by `PublicReadRateLimitTests`.
- [x] `PaginationTests` extended: max-page clamp, `ToSkip` overflow + sanity cases.
- [x] `dotnet build` clean; full `tests/ArggonStores.Api.Tests` green (988 passed).

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #82

### 2026-09-16 @Arggon
Review verdict (coordinator): APPROVED. PR #111: Normalize clampea page a 1..MaxPage (10_000), nuevo Pagination.ToSkip calcula el offset en long sobre entradas clampeadas — adoptado en los 10 sitios Skip de repositorios (defense in depth en StorefrontProductRepository aunque el servicio normaliza antes). Punto 2 del ítem resuelto como ya-satisfecho: verificado que GET /api/storefront/products ya lleva [EnableRateLimiting("PublicReadPolicy")] (trabajo previo mergeado; la premisa del ítem estaba desactualizada). Test de integración page=int.MaxValue → 200. 988/988 Api.Tests.
