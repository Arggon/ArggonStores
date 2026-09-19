---
type: bug
status: in_progress
id: bug-webtests-parallel-stall-under-load
title: "Web.Tests: corrida paralela completa se cuelga (testhost idle) bajo contencion de CPU"
assignee: Arggon
branch: fix/bug-webtests-parallel-stall-under-load
parent: story-imported-issues
labels: [tests, reliability]
created: "2026-09-18"
updated: "2026-09-19"
claimed_at: "2026-09-19T16:19:28.895Z"
worktree_path: /home/arggon/Projects/ArggonStores-bug-webtests-parallel-stall-under-load
---


<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/bug-webtests-parallel-stall-under-load.md
  Leaves live only under a story. id is the filename stem: bug-webtests-parallel-stall-under-load.
  CLI `arggon create bug webtests-parallel-stall-under-load` adds the bug- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Web.Tests: corrida paralela completa se cuelga (testhost idle) bajo contencion de CPU

## Context

<!-- What went wrong / how to reproduce. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-18 @Arggon
Patron recurrente de stall de la suite Web bajo carga concurrente: (1) ronda 1: testhost 31 min a CPU ~0; (2) PR #445: fallo transitorio UndoRemoveAsync en corrida completa, verde aislado; (3) PR #447: deadlock 3x reportado en arbol virgen bajo contencion, serializada pasa ~15s, coordinator no lo reprodujo (1371/1371 en 4s). Hipotesis: thread pool/xUnit scheduler starved, no deadlock logico. Sugerencia: reproducir con carga sintetica; evaluar MaxParallelThreads en runsettings para corridas locales concurrentes.

### 2026-09-18 @Arggon
Datapoint adicional (PR #448, mismo patron): 2 cuelgues de testhost EN EL ARRANQUE (antes de correr cualquier test) bajo carga pesada de agentes concurrentes + 1 fallo transitorio de DashboardPageTest.Renders_MetricsFromMockedService (archivo no tocado, 3/3 verde aislado). Consistente con starvation del scheduler al levantar testhost bajo contencion.
