---
type: task
status: in_progress
id: task-issue-12
title: "issue #12: Web: extraer los QueryOptions inline restantes (16 sitios en 9 servicios) a campos static readonly"
assignee: Arggon
branch: feat/task-issue-12
parent: story-imported-issues
labels: [blazor, refactor, architectural-debt]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T12:50:06.714Z"
issue: 12
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-12
---
Seguimiento del code review de #304 (PR #416): la extracción de `CatalogOptions` en `StorefrontService` dejó al descubierto que el patrón "inline `new QueryOptions`" sigue presente en el resto del frontend.

Inventario actual (16 sitios en 9 archivos, `StaleTime/RetryCount`):

- `SaleService.cs` 87, 96 — 2m/2 (par idéntico; el archivo ya tiene `SalesListOptions`/`StatsOptions` estáticos)
- `MarketplaceClientService.cs` 47, 56 — 5m/2 (par idéntico; verificar si duplica `PublicOptions` de la línea 17)
- `ProductService.cs` 60 — 30s/3 (= valores de `QueryOptions.Default`), 70 — 2m/2, 80 — 5m/2 (convive con estáticos en 25/32)
- `CashShiftService.cs` 23, 62, 71, 82 — 4 sitios
- `StoreSettingsService.cs` 27 — 5m/2 · `StoreProductClientService.cs` 22 — 2m/2 · `StorePricingClientService.cs` 28 — 30m/2 · `StoreInventoryClientService.cs` 22 — 1m/2 · `OrderService.cs` 45 — 1m/2

Ya están 100% estáticos: `StoreCrudService`, `DashboardService`, `StockVersionService`, `CategoryService`, `StorefrontService` (tras #416).

**Criterio de seguridad para compartir instancias**: `QueryOptions` es seguro de compartir entre métodos solo porque todas sus propiedades son `init`-only (`QueryCacheService.cs:251-260`) y `GetOrFetchAsync` solo las lee. Si algún día cambian a `set`, el sharing se vuelve un peligro cross-request; el comentario de `StorefrontService.CatalogOptions` documenta esa precondición — replicarla en cada campo nuevo.

**Criterios de aceptación**

- [x] Ningún método de servicio en `src/blazor/ArggonStores.Web/Services` construye `QueryOptions` inline (`rg -n "new QueryOptions" src/blazor/ArggonStores.Web/Services` solo muestra los campos estáticos y `QueryOptions.Default`)
- [x] Pares con valores idénticos comparten un solo campo (no duplicar estáticos con mismos valores)
- [x] Comentario de precondición init-only en cada campo compartido
- [x] `dotnet test` verde; cero cambios de comportamiento (mismos valores StaleTime/RetryCount/RefetchInterval/AbsoluteExpiration)

**Verification (2026-09-17, branch `feat/task-issue-12`)**

Site count: 16 inline sites in 9 files before → 0 after (`rg -n "new QueryOptions" src/blazor/ArggonStores.Web/Services` returns no matches; remaining constructions are target-typed `new()` inside static field declarations plus the one `QueryOptions.Default` reference). 13 new `private static readonly QueryOptions` fields were added, and the identical pairs each collapse into a single field:

- `SaleService`: `SaleOptions` (2m/2) shared by `GetSaleAsync` + `GetSaleByExternalIdAsync`
- `MarketplaceClientService`: `MarketplaceOptions` (5m/2) shared by `SearchMarketplaceAsync` + `GetProductStoresAsync`; NOT merged with `PublicOptions` (10m + 1h absolute expiration — different values)
- `ProductService`: `ProductOptions` (2m/2), `TopSellingOptions` (5m/2); `GetProductByBarcodeAsync` now passes the existing `QueryOptions.Default` (its inline 30s/3 matched the defaults exactly)
- `CashShiftService`: `CurrentShiftOptions` (10s/2), `ShiftsListOptions` (1m/2), `ShiftReportOptions` (5m/2), `PendingReconciliationOptions` (30s/2) — four distinct value sets, no sharing
- `StoreSettingsService`: `SettingsOptions` (5m/2) · `StoreProductClientService`: `StoreProductsOptions` (2m/2) · `StorePricingClientService`: `PriceHistoryOptions` (30m/2) · `StoreInventoryClientService`: `InventoryOptions` (1m/2) · `OrderService`: `OrderDetailOptions` (1m/2)

The init-only precondition comment from `StorefrontService.CatalogOptions` is replicated verbatim on every new field, and also documented on `QueryOptions.Default` itself in `QueryCacheService.cs` (the canonical shared instance). Parity evidence: `dotnet build` (root `ArggonStores.slnx`) 0 errors; `dotnet test tests/ArggonStores.Web.Tests` 1066/1066 passed with the test files unchanged (query-shape tests such as `StorefrontServiceCartSubdomainTests` pin the wire format); all StaleTime/RetryCount/RefetchInterval/AbsoluteExpiration values byte-identical to the inline originals.


---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #12

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #177: los 16 sitios inline en 9 archivos -> 0; patron per-service static readonly siguiendo el precedente CatalogOptions; pares identicos comparten campo (SaleService, Marketplace), CashShift conserva 4 distintos, Barcode reusa Default tras verificar que sus valores matcheaban. Adicion documentada: precondicion init-only del sharing en QueryOptions.Default. Paridad por suites sin cambios (1066/1066).
