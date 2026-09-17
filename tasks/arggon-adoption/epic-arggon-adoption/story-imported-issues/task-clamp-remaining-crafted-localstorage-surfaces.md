---
type: task
status: in_progress
id: task-clamp-remaining-crafted-localstorage-surfaces
title: Clamp remaining crafted-localStorage surfaces
assignee: Arggon
branch: feat/task-clamp-remaining-crafted-localstorage-surfaces
parent: story-imported-issues
labels: [blazor, reliability]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T15:05:37.045Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-clamp-remaining-crafted-localstorage-surfaces
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-clamp-remaining-crafted-localstorage-surfaces.md
  Leaves live only under a story. id is the filename stem: task-clamp-remaining-crafted-localstorage-surfaces.
  CLI `arggon create task clamp-remaining-crafted-localstorage-surfaces` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Clamp remaining crafted-localStorage surfaces

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] PosCartState.GetStockCap guards the stock cast: `Math.Clamp(item.Stock, 0m, int.MaxValue)` before floor/cast, negatives floor the cap at 0, and the unit cap is bounded to `[0, int.MaxValue]` so the `(int)` casts at the AddItem/UpdateQuantity call sites cannot overflow (mirrors the UnitProductModal precedent from PR #172).
- [x] StorefrontCartState money sums (GetSubTotal/GetTaxTotal/GetTotal) saturate bidirectionally instead of throwing OverflowException on crafted lines, via a saturating per-line `LineAmount` helper and `SaturatingMath.Sum`/`Add`; negative results floor at 0. Display-level only — the server remains authoritative for money.
- [x] Sweep of both files for other unchecked arithmetic over localStorage-hydrated values: POS money sums (same class, fixed), POS AddItem unit/weight merge adds, POS UpdateQuantity `(int)qty` cast, POS CalculateLineTotal product, and StorefrontCartState AddItem/undo/conflict-merge quantity adds — all routed through the new saturating helpers.
- [x] Saturation pattern made single-source: `SaturatingMath` (Shared/Cart) now owns the Add/Multiply/Sum clamps; `CartQuantityMath.SumFor` delegates its accumulation core to `SaturatingMath.Sum` (behavior-identical, CartQuantityMathTest pins unchanged).
- [x] Tests: new `SaturatingMathTest` (15 cases), crafted Stock near MaxValue / negative → sane cap via `GetStockCap` and end-to-end through `InitializeAsync`, crafted money lines near MaxValue → no exception and saturating totals, negative lines floor at 0 (POS + Storefront). `dotnet build` green at root; `dotnet test tests/ArggonStores.Web.Tests`: 1221/1221 passed.

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #172 (bug-issue-48). Quedan 2 superficies de la misma clase crafted-localStorage: (1) PosCartState.GetStockCap (src/blazor/ArggonStores.Web/Services/PosCartState.cs:231) tiene (int)Math.Floor(item.Stock) sin guardar - no crashea pero produce un cap de UI basura para Stock craftado; (2) las sumas de dinero de StorefrontCartState (UnitPrice * Quantity sobre lineas craftadas) pueden OverflowException. Aplicar el patron de saturacion de CartQuantityMath.SumFor.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #188: SaturatingMath compartido (Add/Multiply/Sum bidireccional, Sum floor 0) y SumFor ahora delega en el - clamp single-source; GetStockCap con Clamp antes del cast (correccion de premisa: decimal->int en .NET SIEMPRE es checked, el item decia que no crasheaba - el vector cerrado es un OverflowException real en merge/update de POS, y un cap basura que podia hacer lanzar Clamp min>max al stepper); sumas de dinero de ambos estados saturadas (display-only, server autoritativo); sweep: 6 sitios extra de la misma clase corregidos. 1221/1221. Follow-up archivado: sanitizacion de lineas craftadas al cargar en POS (mirror del filtro de Storefront).
