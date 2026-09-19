---
type: task
status: todo
id: task-bound-debounce-seam-await-under-load
title: Bound del await del seam de debounce (WaitAsync timeout) — fix de raiz del stall bajo carga
parent: story-imported-issues
labels: [tests, reliability]
created: "2026-09-19"
updated: "2026-09-19"
---


<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-bound-debounce-seam-await-under-load.md
  Leaves live only under a story. id is the filename stem: task-bound-debounce-seam-await-under-load.
  CLI `arggon create task bound-debounce-seam-await-under-load` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Bound del await del seam de debounce (WaitAsync timeout) — fix de raiz del stall bajo carga

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-19 @Arggon
Origen: PR #467 (investigacion del stall). Ambas capturas independientes del hang aterrizan en tests del seam de debounce (SalesHistoryPageTest.DebouncedSearch_RapidKeystrokes; ProductSearchTest.SearchInput_TriggersDebouncedSearch). Fix candidato de raiz: acotar el 'await cut.Instance.SearchDebounceTaskForTests' con Task.WaitAsync(timeout) en los tests del seam (y evaluar el mismo bound en el seam de produccion si aplica), para que un await suspendido por starvation aborte en vez de colgar la corrida. Los awaiter del seam: Storefront, SalesHistory, Inventory (precedentes #158/#216/#434). Tocar cuando no haya agentes en esas areas.
