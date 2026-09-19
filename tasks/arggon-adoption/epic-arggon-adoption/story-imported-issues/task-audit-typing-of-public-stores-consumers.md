---
type: task
status: in_progress
id: task-audit-typing-of-public-stores-consumers
title: Audit typing of public stores consumers
assignee: Arggon
branch: feat/task-audit-typing-of-public-stores-consumers
parent: story-imported-issues
labels: [blazor]
created: "2026-09-17"
updated: "2026-09-19"
claimed_at: "2026-09-19T16:25:23.431Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-audit-typing-of-public-stores-consumers
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-audit-typing-of-public-stores-consumers.md
  Leaves live only under a story. id is the filename stem: task-audit-typing-of-public-stores-consumers.
  CLI `arggon create task audit-typing-of-public-stores-consumers` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Audit typing of public stores consumers

## Context

Follow-up of task-fix-storecrudservice-type-mismatch-on-stores-list (PR #210 pattern): audit every Blazor consumer of `/api/public/stores` for the same JSON-shape-tolerated type mismatch, and align typing to the canonical Shared DTO if found.

Audit result: 1 mismatch found and fixed. `GET /api/public/stores` serializes `List<StoreSummaryDto>` (`PublicController.GetAll`) but `MarketplaceClientService.GetPublicStoresAsync` deserialized `List<PublicStoreDto>` — the shape of the OTHER endpoint (`/{subdomain}`), so Phone/Email/Hours/Latitude/Longitude/CurrencySymbol/CurrencyCode silently defaulted (phantom fields). Consumers (Homepage, StoreSearch) only use Name/Address/Subdomain, all present in the summary. `StorefrontService` is NOT a consumer (only `/api/storefront/*`). Full inventory in the item comment.

## Acceptance

- [x] Contrato auditado con inventario endpoint→DTO→consumidores (comentario del ítem): `GET /api/public/stores` → `List<StoreSummaryDto>`; `GET /api/public/stores/{subdomain}` → `PublicStoreDto`; consumidores: MarketplaceClientService (lista + detalle), Homepage.razor, StoreSearch.razor, StoreDetail.razor; StorefrontService/StoreCrudService sin consumo del endpoint auditado.
- [x] Mismatch corregido con el patrón #210: `IMarketplaceClientService.GetPublicStoresAsync` y `MarketplaceClientService.GetPublicStoresAsync` retipados a `QueryResult<List<StoreSummaryDto>>` (DTO canónico de `ArggonStores.Shared`, sin duplicar); consumidores `Homepage.razor` y `StoreSearch.razor` alineados.
- [x] Contrato fijado por tests: `tests/ArggonStores.Web.Tests/Services/MarketplaceClientServiceTests.cs` (3 tests nuevos: URL+forma summary, cache bajo `stores:public`, by-subdomain mantiene `PublicStoreDto`); mocks de página actualizados a `StoreSummaryDto`.
- [x] `dotnet build` verde (0 errores); `dotnet test tests/ArggonStores.Web.Tests` 1387/1387.

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #210 (task-fix-storecrudservice-type-mismatch). Mismo patron de type mismatch a auditar: /api/public/stores devuelve List<StoreSummaryDto> y los clientes Blazor (StorefrontService/marketplace) podrian estar bindeando List<StoreDto> o shapes distintas. Verificar y alinear tipos como en #210.

### 2026-09-19 @Arggon
Auditoría cerrada: 1 type mismatch encontrado y corregido (patrón #210). Inventario endpoint→DTO→consumidores:

| Endpoint (API serializa) | DTO real | Cliente Blazor (binding) | Veredicto |
| --- | --- | --- | --- |
| GET /api/public/stores (PublicController.GetAll) | List<StoreSummaryDto> | MarketplaceClientService.GetPublicStoresAsync → List<PublicStoreDto> | MISMATCH → retipado a List<StoreSummaryDto> |
| GET /api/public/stores/{subdomain} (PublicController.GetBySubdomain, via PublicStoreMapper) | PublicStoreDto | MarketplaceClientService.GetPublicStoreAsync → PublicStoreDto | OK |
| /api/storefront/* (products/carts/categories) | StorefrontProductDto/StorefrontCategoryDto/PublicCartDto | StorefrontService → mismos DTOs | OK — StorefrontService NO consume /api/public/stores |
| GET /api/stores (StoresController.GetAll) | List<StoreSummaryDto> | StoreCrudService → List<StoreSummaryDto> | OK (ya corregido en #210) |

Consumidores de la lista: Pages/Marketplace/Homepage.razor y StoreSearch.razor (solo Name/Address/Subdomain — todos en StoreSummaryDto); StoreDetail.razor usa el by-subdomain (PublicStoreDto, correcto). El mismatch era tolerado por forma JSON: Phone/Email/Hours/Lat/Long/CurrencySymbol/CurrencyCode quedaban fantasma (siempre default) al bindear PublicStoreDto sobre summaries. Fix: interface+impl retipados, páginas alineadas, 3 tests nuevos en MarketplaceClientServiceTests.cs (URL+forma, cache stores:public, by-subdomain fija PublicStoreDto). Evidencia: dotnet build 0 errores; Web.Tests 1387/1387.

### 2026-09-19 @Arggon
Review verdict (coordinator): APPROVED. PR #463 — mismatch real encontrado y corregido con el patron #210 (GetPublicStoresAsync retipado a List<StoreSummaryDto> canonico del Shared; el hipotetico List<StoreDto> del item era PublicStoreDto en realidad, con campos fantasma Phone/Email/Hours/Currency por tolerancia JSON); inventario completo endpoint→DTO→consumidores documentado; 3 tests de contrato nuevos fijando URL + shape summary + cache key; StorefrontService verificado NO consumidor del endpoint. Suite 1387/1387. Mergeado en dev.
