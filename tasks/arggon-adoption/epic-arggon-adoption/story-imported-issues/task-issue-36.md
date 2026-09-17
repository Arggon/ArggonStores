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

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #36
