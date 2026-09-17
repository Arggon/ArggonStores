---
type: task
status: in_progress
id: task-migrate-remaining-text-selectors-in-inventory-modal-tests
title: Migrate remaining text selectors in inventory modal tests
assignee: Arggon
branch: feat/task-migrate-remaining-text-selectors-in-inventory-modal-tests
parent: story-arggon-adoption
labels: [tests]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T09:04:29.718Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-migrate-remaining-text-selectors-in-inventory-modal-tests
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-migrate-remaining-text-selectors-in-inventory-modal-tests.md
  Leaves live only under a story. id is the filename stem: task-migrate-remaining-text-selectors-in-inventory-modal-tests.
  CLI `arggon create task migrate-remaining-text-selectors-in-inventory-modal-tests` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Migrate remaining text selectors in inventory modal tests

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] data-testid added to cancel/primary buttons of InventoryDescriptionModal (`inventory-description-modal-cancel`, `inventory-description-modal-save`) and InventoryDeleteConfirmation (`inventory-delete-modal-cancel`, `inventory-delete-modal-confirm`)
- [x] All text-based selectors migrated to data-testid in InventoryDescriptionModalTest and InventoryDeleteConfirmationTest (including the `Assert.Contains("Cancelar", cut.Markup)` assertion)
- [x] `dotnet build` green at root; `dotnet test tests/ArggonStores.Web.Tests` all green

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #161 (task-issue-25). Quedan 2 selectores por texto Cancelar en InventoryDescriptionModalTest e InventoryDeleteConfirmationTest (componentes fuera del layout compartido PosAddItemModalLayout). Agregar data-testid y migrar, mismo patron que #161.

### 2026-09-17 @Arggon
Implementation notes: the weak `Assert.Contains("Eliminar", cut.Markup)` assertion (substring of "Eliminarás" in the modal body, so it passed even without the button) was also migrated to a `[data-testid='inventory-delete-modal-confirm']` presence check. Presence assertions use `cut.Find("[data-testid='…']")` (suite-wide idiom, e.g. UnitProductModalTest) — a single-quoted `Assert.Contains("data-testid='…'", cut.Markup)` substring never matches bUnit markup, which renders double-quoted attributes. Out-of-scope sweep result: text-based selectors remain in InventoryStockModalTest, InventoryPriceModalTest, InventoryCategoryModalTest, CartTest, Storefront*Test, ProductFormModalTest, QuantityStepperTest, StoreSettingsPageTest, StoreDetailsPageTest, InventoryPageTest, CheckoutPaymentModalTest, PendingOrdersSidebarTest — candidates for follow-up items.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #174: testids en ambos modals (cancel/confirm/save), migracion completa de los 4 selectores - incluyendo uno debil (Assert.Contains Eliminar matcheaba la substring Eliminaras del body) y un bug del intento previo (Contains con comillas simples sobre atributos double-quoted nunca matcheaba - idiom correcto: cut.Find). 1048/1048. Sweep documentado en el item: quedan selectores por texto en ~18 archivos de test (follow-up de migracion masiva si se quiere).
