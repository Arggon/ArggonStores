---
type: task
status: in_progress
id: task-mirror-storefront-crafted-line-load-filter-in-poscartstate
title: Mirror Storefront crafted-line load filter in PosCartState
assignee: Arggon
branch: feat/task-mirror-storefront-crafted-line-load-filter-in-poscartstate
parent: story-imported-issues
labels: [blazor, reliability]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T20:30:55.146Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-mirror-storefront-crafted-line-load-filter-in-poscartstate
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-mirror-storefront-crafted-line-load-filter-in-poscartstate.md
  Leaves live only under a story. id is the filename stem: task-mirror-storefront-crafted-line-load-filter-in-poscartstate.
  CLI `arggon create task mirror-storefront-crafted-line-load-filter-in-poscartstate` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Mirror Storefront crafted-line load filter in PosCartState

## Context

PR #188 review follow-up: `PosCartState.InitializeAsync` hydrated persisted POS cart lines without a crafted-line filter (Storefront's `StorefrontCartState.InitializeAsync` has a drop-on-load filter). Crafted negative `Quantity`/`Weight` lines rendered as negative quantities in the POS cart (money totals already saturate; line display and `Cart.razor` comparisons saw raw values).

## Acceptance

- [x] Persisted negative-quantity line is dropped on load; valid lines are kept (`InitializeAsync_NegativeStoredQuantity_DropsLine`).
- [x] Persisted zero-quantity line is dropped on load (`InitializeAsync_ZeroStoredQuantity_DropsLine`).
- [x] Weight line with a 2-decimal (on-grid per #203) weight loads unchanged (`InitializeAsync_TwoDecimalStoredWeight_KeptAsIs`).
- [x] Negative / zero / null stored weight lines are dropped on load — no negative quantity renders in the POS cart (`InitializeAsync_NegativeStoredWeight_DropsLine`, `InitializeAsync_ZeroOrNullStoredWeight_DropsLines`).
- [x] Negative unit-price line dropped on load, mirroring the storefront filter (`InitializeAsync_NegativeStoredUnitPrice_DropsLine`).
- [x] Product decision recorded: silent drop (storefront parity); no stock clamp at load — no trusted stock reference exists at POS load time (the persisted `Stock` snapshot is itself untrusted localStorage), server sale validation stays authoritative.
- [x] `dotnet build` green; `tests/ArggonStores.Web.Tests` green (`CartStateTest` family 181/181, full suite green on rerun — one known debounce-timing flake in `InventoryPageTest` passes isolated).

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #188 (task-clamp-remaining-crafted-localstorage-surfaces). PosCartState.InitializeAsync no filtra lineas craftadas al cargar (a diferencia del filtro drop-on-load de Storefront): lineas con Quantity/Weight negativas siguen renderizando cantidades negativas (los totales ya saturan a 0 pero el display y las comparaciones de Cart.razor las ven). Espejar el filtro de Storefront cerraria esta clase de ataque en la raiz del POS. Decision de producto menor: drop silencioso vs marcar linea invalida.

### 2026-09-17 @Arggon
Implemented on branch feat/task-mirror-storefront-crafted-line-load-filter-in-poscartstate (draft PR vs dev).

Filter added to PosCartState.InitializeAsync, mirroring the storefront drop-on-load filter:
- Dropped SILENTLY on load (product decision: silent drop, storefront parity — a line with no sellable representation has no useful marked-invalid state in the POS; the operator re-adds the product): negative/zero/null Weight weight lines (the PR #188 gap — they rendered as negative quantities and leaked into Cart.razor IsAtCap/GetStockCap), non-positive unit quantities, sub-grid weights (existing #190 rule), and negative UnitPrice (storefront parity).
- KEPT unchanged: on-grid lines, including 2-decimal weights (valid under the #203 canonical rule).
- NOT done: stock clamping at load — PosCartState has no product-catalog reference at load time and the persisted Stock snapshot is itself untrusted localStorage; server sale validation stays authoritative (CheckoutFacade.SaleQuantity already floors weight lines at 0).
Tests: 6 new CartStateTest cases; CartStateTest family 181/181; full Web.Tests 1296/1296 (one known debounce-timing flake in InventoryPageTest seen once, passes isolated).

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #205: el gap real era peso negativo/cero (la normalizacion de #190 solo snapeaba pesos ya positivos) - ahora drop-silencioso de weight <=0/null, cantidades unitarias <=0 y precios negativos; lineas de 2 decimales se conservan (validas desde #203); sin clamp de stock en carga (POS no tiene catalogo de referencia y el sale payload ya floorea a 0). 6 tests; 1296/1296. Notas: CartItem POS deserializa directo (guid invalido cae al catch de carrito vacio); placeholder Quantity de weight sin validar es display-inert.
