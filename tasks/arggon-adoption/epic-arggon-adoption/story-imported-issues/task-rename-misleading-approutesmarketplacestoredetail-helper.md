---
type: task
status: in_progress
id: task-rename-misleading-approutesmarketplacestoredetail-helper
title: Rename misleading AppRoutes.MarketplaceStoreDetail helper
assignee: Arggon
branch: feat/task-rename-misleading-approutesmarketplacestoredetail-helper
parent: story-imported-issues
labels: [blazor, cleanup]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T15:09:36.181Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-rename-misleading-approutesmarketplacestoredetail-helper
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-rename-misleading-approutesmarketplacestoredetail-helper.md
  Leaves live only under a story. id is the filename stem: task-rename-misleading-approutesmarketplacestoredetail-helper.
  CLI `arggon create task rename-misleading-approutesmarketplacestoredetail-helper` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Rename misleading AppRoutes.MarketplaceStoreDetail helper

## Context

`AppRoutes.MarketplaceStoreDetail(subdomain)` returned the Storefront URL
(`marketplace/stores/{subdomain}`), NOT the StoreDetail route
(`/marketplace/stores/{subdomain}/detail`). The name misled an analysis (PR #178
review follow-up). Pure rename to `MarketplaceStore`; generated URLs are
byte-identical.

## Acceptance

- [x] `AppRoutes.MarketplaceStoreDetail` renamed to `AppRoutes.MarketplaceStore`; returned URL unchanged (`marketplace/stores/{subdomain}`)
- [x] All callers updated: `Pages/Storefront.razor.cs`, `Pages/Marketplace/CreateStore.razor`, `tests/ArggonStores.Web.Tests/Pages/MarketplaceCreateStoreTest.cs` (grep for `MarketplaceStoreDetail` in src/ + tests/ returns nothing)
- [x] `dotnet build` (root `ArggonStores.slnx`) green
- [x] `dotnet test tests/ArggonStores.Web.Tests` fully green

## Notes

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #184: rename MarketplaceStoreDetail -> MarketplaceStore con XML doc que declara explicitamente que es la ruta del storefront (no el /detail de StoreDetail - la causa raiz del naming era real: StoreDetail.razor existe en esa ruta); 2 callers actualizados + test renombrado por el mismo defecto de naming (aceptado, mismo defecto); URLs byte-identicas; auditoria de AppRoutes: ningun otro helper enganoso. 1188/1188 sin reruns.
