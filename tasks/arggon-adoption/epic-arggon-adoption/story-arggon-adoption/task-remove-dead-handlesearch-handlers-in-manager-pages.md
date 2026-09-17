---
type: task
status: in_progress
id: task-remove-dead-handlesearch-handlers-in-manager-pages
title: Remove dead HandleSearch handlers in manager pages
assignee: Arggon
branch: feat/task-remove-dead-handlesearch-handlers-in-manager-pages
parent: story-arggon-adoption
labels: [blazor, cleanup]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T09:04:16.625Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-remove-dead-handlesearch-handlers-in-manager-pages
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-remove-dead-handlesearch-handlers-in-manager-pages.md
  Leaves live only under a story. id is the filename stem: task-remove-dead-handlesearch-handlers-in-manager-pages.
  CLI `arggon create task remove-dead-handlesearch-handlers-in-manager-pages` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Remove dead HandleSearch handlers in manager pages

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] Deadness verified: repo-wide grep for `HandleSearch` shows no markup binding (`@onkeyup`/`@onkeydown`) and no test caller for Inventory or SalesHistory; only `HandleSearchInput` is bound via `@bind:after` (Inventory.razor:41, SalesHistory.razor:27). Same-named `HandleSearchKey`/`HandleSearchKeyDown` in Homepage/ProductSearch are distinct, bound methods.
- [x] `HandleSearch(KeyboardEventArgs)` removed from both `src/blazor/ArggonStores.Web/Pages/Inventory.razor.cs` and `src/blazor/ArggonStores.Web/Pages/SalesHistory.razor`; live `HandleSearchInput` kept.
- [x] Sibling sweep: every other private handler in both pages is bound (markup `@onclick`/`@bind:after` or component callbacks like `OnSuccess`/`OnStockSaved`). No other dead handlers found.
- [x] `dotnet build` (root slnx): 0 errors. `dotnet test tests/ArggonStores.Web.Tests`: 1047/1048 passed; 1 failure (`StorefrontCartStateTest.SyncCartWithServer_ConflictPersists_AdoptsServerState`, unrelated page) is a known flake — passes in isolation on rerun.

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #159 (task-replace-remaining-systemtimerstimer-debounces). HandleSearch(KeyboardEventArgs) en Inventory.razor.cs y SalesHistory.razor.cs no esta bindeado en el markup (solo bind:after HandleSearchInput) - dead code portado por scope. Evaluar eliminacion (verificar que ningun otro caller exista).

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #171: deadness verificada independientemente (grep -w HandleSearch: solo las 2 definiciones privadas, sin binding en markup ni invocaciones en tests; los parecidos HandleSearchKeyDown/HandleSearchSearchKey son metodos distintos y bindeados). Removidos de ambos; HandleSearchInput vivo conservado; sweep de hermanos: ningun otro handler muerto. Nota: el PR estaba COMPLETO de la sesion interrumpida anterior (claim+commit+PR) - el nuevo agente verifico sin duplicar. 1047/1048 (flake conocido).
