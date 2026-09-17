---
type: task
status: in_progress
id: task-issue-36
title: "issue #36: Tests: migrate remaining MakeProduct/MakeItem duplicates to StorefrontTestFixtures"
assignee: Arggon
branch: feat/task-issue-36
parent: story-imported-issues
labels: []
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T15:33:41.815Z"
issue: 36
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-36
---
Follow-up of #289 (PR #378).

PR #378 consolidated fixtures in 6 storefront test classes, but local builders remain in files out of scope:

- `StorefrontPaginationTest.cs:53` MakeProduct + SetupPagedProducts helpers
- `StorefrontPaymentReturnTest.cs:56` MakeProduct + SetupProducts
- `InventoryPageTest.cs:65` MakeProduct (ProductDto — incompatible signature, needs adapter or separate helper)
- `ProductSearchTest.cs:24`, `InventoryStockModalTest.cs:23`, `InventoryPriceModalTest.cs:23`, `CartStateTest.cs:95`, `PosQuickAddServiceTest.cs:21` MakeProduct variants
- `CheckoutPanelTest.cs:7`, `CartTest.cs:7` MakeItem clones
- `WeightEntryModalTest.cs:61` MakeWeightProduct over legacy ProductDto (consolidate only when the legacy modal is deprecated; do not force StorefrontProductDto onto it)

Proposed: migrate the StorefrontProductDto/CartItem ones to `Common/StorefrontTestFixtures` one class at a time, verifying with `dotnet test tests/ArggonStores.Web.Tests --filter <Class>` per step. Keep ProductDto-based builders separate.

## Acceptance

- [x] Re-counted ACTUAL remaining builders (body list was stale: PR #163 had already migrated the cart Pages tests via `using static`; CartQuantityMathTest uses fixtures).
- [x] StorefrontProductDto builders consolidated into `Common/StorefrontTestFixtures`: deleted local `MakeProduct(string)` in StorefrontPaginationTest, StorefrontPaymentReturnTest, StorefrontUrlSyncTest, StorefrontOrderTokenSweepTest (all byte-identical to the fixture default shape; added a `MakeProduct(string name)` convenience overload so positional call sites compile); deleted both `MakeStorefrontProduct` clones (StorefrontCartStateTest, StorefrontCartSyncStatusTest) into one parameterized fixture method.
- [x] CartItem builders consolidated into `StorefrontTestFixtures.MakePosItem` (weight rule, computed LineTotal, IVA 21% family): deleted locals in CartTest, CheckoutPanelTest, CartItemsGridTest (MakeWeightItem/MakeUnitItem), CheckoutFacadeTest (`lineTotal` override preserves its pinned 30m); StorefrontCartAsideTaxBreakdownTest now uses fixture `MakeItem` (gained a `taxRate` param, `quantity: 1m` passed at call sites); UnitProductModalTest.MakeUnitItem is a one-line adapter.
- [x] ProductDto builders kept SEPARATE per body: new `Common/CatalogTestFixtures` with one parameterized `MakeProduct`. ProductSearchTest local fully deleted; InventoryStockModalTest, InventoryPriceModalTest, ProductFormModalTest, PosQuickAddServiceTest, CartStateTest keep one-line adapters (family-default pinned); InventoryPageTest adapter as the body proposed (CategoryId instance field + IsActive).
- [x] Not forced, per body: WeightEntryModalTest (MakeWeightProduct/MakeWeightItem) left untouched until the legacy modal is deprecated.
- [x] Setup* helpers (SetupProducts/SetupPagedProducts*/SetupTopSelling) stay local — they are per-class mock+render wiring over instance fields, not builders.
- [x] `dotnet build` at root: 0 errors. `dotnet test tests/ArggonStores.Web.Tests`: 1238/1238 passed (SalesHistoryPageTest DebouncedSearch flaked once mid-wave, passed on rerun — known flake family).
- [x] Assertions byte-identical: only builder construction moved/parameterized; every built object's field values preserved (including legacy defaults that differ from fixture defaults).

Inventory before → after (object-construction builders per file):
- Before: 18 files with local full builders (4× StorefrontProductDto MakeProduct(string), 2× MakeStorefrontProduct, 6× CartItem MakeItem/MakeCartItem/MakeWeightItem/MakeUnitItem clones, 8× ProductDto MakeProduct/MakeUnitProduct incl. InventoryPage + WeightEntry excluded).
- After: 0 full builders outside fixtures; 7 one-line adapters (InventoryStockModal, InventoryPriceModal, ProductFormModal, PosQuickAdd, CartState, InventoryPage, UnitProductModal×2); 1 deliberate exclusion (WeightEntryModalTest).

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #36

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #191: el body estaba stale (los cart Pages ya estaban migrados via using static de #163) - inventario real: 18 archivos con builders completos, quedan 0 fuera de fixtures (14 eliminados, 7 reducidos a adapters de una linea); MakeProduct overload para call sites posicionales (delegacion posicional documentada - el name: re-resolveria a si mismo), MakePosItem para la familia POS, MakeItem con taxRate; CatalogTestFixtures separado para la familia legacy. 22 archivos (+232/-371), 1238/1238. Regresion real capturada a mitad de ola (quantity default 1m vs 0.5m del fixture). Los SetupProducts/SetupPagedProducts locales quedaron por decision documentada (wiring por instancia, no builders).
