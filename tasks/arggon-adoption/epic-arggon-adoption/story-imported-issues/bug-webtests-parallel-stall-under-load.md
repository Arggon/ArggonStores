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

Under heavy machine load (several concurrent `dotnet test`/`dotnet build` runs, load average several times the core count), the full Web.Tests run intermittently (a) stalls: the testhost stops making progress indefinitely, or (b) fails transiently on wall-clock-based waits (bUnit `WaitFor`, `TestWait`); both heal in isolation. Investigation (`fix/bug-webtests-parallel-stall-under-load`) reproduced both manifestations and captured hang dumps: the stall is machine-level CPU starvation hitting an unbounded async await (two independent captures landed on the debounce-seam tests), NOT xUnit scheduler parallelism — at the captured hang only one test was in flight with the thread pool idle. Mitigation ships as an opt-in runsettings (`concurrent-local.runsettings`) that bounds a stalled run (blame hang dump after 5 min inactivity + 10 min whole-session timeout) and documents the operational pattern in `docs/engineering.md`; the default runsettings, parallelism, and CI are untouched.

## Acceptance

- [x] Reproduced under documented synthetic + sibling-agent load: 2/6 runs stalled (killed at 300s / aborted at 600s), 1/6 transient failure, 3/6 passed; isolated runs 1384/1384 green in ~4-6s.
- [x] Evidence captured: mini hang dump + `dotnet-stack` live stacks (all xUnit runner threads blocked on assembly-completion wait handle, no test thread running, TP idle), blame Sequence XML (1362/1383 completed, 1 in flight), per-attempt logs with load averages.
- [x] Root cause characterized: CPU-starvation stall of an unbounded async await (both captures on debounce-seam tests: `SalesHistoryPageTest.DebouncedSearch_RapidKeystrokes_...`, `ProductSearchTest.SearchInput_TriggersDebouncedSearch`); `MaxParallelThreads` rejected as mitigation with this evidence.
- [x] Mitigation implemented: `concurrent-local.runsettings` (blame hang dump 5 min inactivity, `TestSessionTimeout` 10 min) — validated harmless without load (1384/1384 in 5.7s vs 6.0s default) and effective under load (stalled run aborted bounded at 10 min instead of hanging forever).
- [x] Operational pattern documented in `docs/engineering.md` (Testing expectations → Concurrent local test runs).
- [x] Full suite green without load after changes with default settings (1384/1384, 6.0s) and with the new runsettings (1384/1384, 5.7s).

## Notes

### 2026-09-18 @Arggon
Patron recurrente de stall de la suite Web bajo carga concurrente: (1) ronda 1: testhost 31 min a CPU ~0; (2) PR #445: fallo transitorio UndoRemoveAsync en corrida completa, verde aislado; (3) PR #447: deadlock 3x reportado en arbol virgen bajo contencion, serializada pasa ~15s, coordinator no lo reprodujo (1371/1371 en 4s). Hipotesis: thread pool/xUnit scheduler starved, no deadlock logico. Sugerencia: reproducir con carga sintetica; evaluar MaxParallelThreads en runsettings para corridas locales concurrentes.

### 2026-09-18 @Arggon
Datapoint adicional (PR #448, mismo patron): 2 cuelgues de testhost EN EL ARRANQUE (antes de correr cualquier test) bajo carga pesada de agentes concurrentes + 1 fallo transitorio de DashboardPageTest.Renders_MetricsFromMockedService (archivo no tocado, 3/3 verde aislado). Consistente con starvation del scheduler al levantar testhost bajo contencion.
