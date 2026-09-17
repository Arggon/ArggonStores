---
type: task
status: in_progress
id: task-replace-remaining-systemtimerstimer-debounces
title: Replace remaining System.Timers.Timer debounces
assignee: Arggon
branch: feat/task-replace-remaining-systemtimerstimer-debounces
parent: story-arggon-adoption
labels: [blazor, refactor]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T04:58:16.533Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-replace-remaining-systemtimerstimer-debounces
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-replace-remaining-systemtimerstimer-debounces.md
  Leaves live only under a story. id is the filename stem: task-replace-remaining-systemtimerstimer-debounces.
  CLI `arggon create task replace-remaining-systemtimerstimer-debounces` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Replace remaining System.Timers.Timer debounces

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] SalesHistory.razor search debounce ported from System.Timers.Timer (500 ms) to Task.Delay + TimeProvider + CTS linked to disposeCts (same pattern as Storefront.razor.cs, PR #140).
- [x] Inventory.razor.cs search debounce ported the same way; timer field removed, dispose cancels the pending debounce.
- [x] Deterministic FakeTimeProvider tests per page: rapid keystrokes fire a single load after the 500 ms quiet period; dispose mid-debounce performs no fetch.
- [x] TimeProvider registered in every bUnit test file rendering the pages (SalesHistoryPageTest, InventoryPageTest — 2 files).
- [x] `dotnet build` at root green; `dotnet test tests/ArggonStores.Web.Tests` green (1012/1012).

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #140 (task-issue-56). El patrón nuevo (Task.Delay + TimeProvider + CTS linkeado a disposal, testeable con FakeTimeProvider) quedó aplicado en Storefront; SalesHistory.razor e Inventory.razor siguen con System.Timers.Timer de 500ms para sus búsquedas. Portar con los mismos tests deterministas.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #159: ambos debounces portados al patron Storefront (Task.Delay+TimeProvider+CTS linkeado a disposal); tests deterministas nuevos por pagina; 2 archivos de test para DI. 1012/1012 sin flakes. Hallazgos: HandleSearch(KeyboardEventArgs) en Inventory y SalesHistory parece dead code (no bindeado) - portado por scope, archivado follow-up; toast de Inventory usa Task.Delay(3000) pelado (menor).
