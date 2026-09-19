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

### 2026-09-19 @Arggon
Investigacion completada (worktree fix/bug-webtests-parallel-stall-under-load, 12 cores/31GB, xunit 2.9.3 + xunit.runner.visualstudio 3.1.4, suite 1384 tests).

REPRODUCCION: SI, intermitente y consistente con los datapoints historicos. 6 intentos de suite completa bajo carga (2-3 loops de dotnet test + 2 loops de dotnet build --no-incremental sobre copias del repo en /tmp, load average 22-91 sobre 12 cores; en algunos intentos ademas contencion real de agentes hermanos): 2/6 STALL (attempt 2: sin progreso, killed a los 300s; attempt 6: abortado por session timeout a los 600s con 1335/1384), 1/6 fallo transitorio (attempt 5: CheckoutPageTest.OverlappingScan... bUnit WaitForFailedException check-count 1, el mensaje canonical de bUnit para hardware saturado), 3/6 pasaron (4-15s). Sin carga: 1384/1384 en 4-6s siempre.

DIAGNOSTICO (evidencia dura, attempt 3): --blame-hang disparo a los 2 min de inactividad; Sequence XML: 1362/1383 completados, 1 UNICO test in-flight (SalesHistoryPageTest.DebouncedSearch_RapidKeystrokes_FiresSingleLoadAfterQuietPeriod); dotnet-stack sobre el testhost vivo: todos los threads del runner bloqueados en WaitHandle (VsTestRunner.RunTests -> List.ForEach -> WaitOneNoCheck y RunTestsInAssembly async), CERO threads ejecutando tests, thread pool idle (workers en LowLevelLifoSemaphore.Wait). Firma clasica de metodo async SUSPENDIDO en un await que nunca se reanuda (no deja stack). Segunda muestra independiente (attempt 6): ultimo test completado antes del stall = ProductSearchTest.SearchInput_TriggersDebouncedSearch — MISMA familia (seam de debounce con Task.Delay + TimeProvider + await sin bound). El await sin timeout  (SalesHistory.razor ScheduleDebouncedSearchLoad/searchDebounceTask) es el candidato de root cause: bajo starvation el reanudado de la continuacion/dispatcher no llega y el await cuelga para siempre. Los fallos transitorios comparten raiz: waits de wall-clock (bUnit WaitFor 1s default, TestWait 1s) que no pueden ganar la carrera bajo oversubscription.

CONCLUSION CLAVE: NO es paralelismo del scheduler xUnit (1 solo test in-flight al colgar, TP idle). Por eso MaxParallelThreads en coverlet.runsettings queda DESCARTADO como mitigacion: no prevendria el stall y penalizaria TODAS las corridas (incluida CI) — opcion (a) del brief rechazada con evidencia.

MITIGACION ELEGIDA (b+c): runsettings separado OPT-IN concurrent-local.runsettings (raiz) + patron operativo documentado en docs/engineering.md (Testing expectations -> Concurrent local test runs). Contenido: blame datacollector con HangDumpEnabled/HangDumpTimeout 5 min/HangDumpType Mini + RunConfiguration.TestSessionTimeout 600000 ms de backstop. Efecto validado: (1) inocuo sin carga — 1384/1384 en 5.7s con el nuevo runsettings vs 6.0s con default (collector aceptado sin warnings); (2) eficaz bajo carga — attempt 6, el stall que antes colgaba para siempre quedo ACOTADO: 'Aborting test run: test run timeout of 600000 milliseconds exceeded' a los 10 min exactos, rc=1. El camino hang-dump+sequence quedo demostrado en attempt 3 via --blame-hang CLI. Receta de diagnostico documentada: dotnet-stack report -p <testhost-pid> en vivo, dotnet-dump analyze para stacks (dumpasync requiere HangDumpType Full — con Mini da 'Unable to find required type').

GATES: dotnet build 0 errores; suite completa verde sin carga tras los cambios tanto con default (1384/1384, 6.0s) como con concurrent-local.runsettings (1384/1384, 5.7s). Cambios: concurrent-local.runsettings (nuevo), docs/engineering.md, acceptance del item. Default/CI intactos.

DESVIOS/NOTAS: (1) parte de la carga de mis primeros intentos incluyo 3 loops de build que por un bug de mi script (sin $DIR en el cmdline y pkill patterns que no matcheaban) reconstruyeron el checkout primario en loop — avisado al coordinator, procesos matados y verificados 0 leftovers; los stalls siguen siendo evidencia valida de starvation bajo oversubscription severa. (2) No se toco codigo de tests/componentes: una correccion del seam de debounce (await con bound, p.ej. debounceTask.WaitAsync(timeout)) es el fix de raiz candidato pero toca archivos en uso por otros agentes (SalesHistory/ProductSearch/Storefront/Inventory); queda como follow-up sugerido para cuando el arbol este tranquilo. (3) Dump/sequence de evidencia quedaron en TestResults/ (gitignored): tests/ArggonStores.Web.Tests/TestResults/bd55e99e-.../dotnet_80696_20260919T133738_hangdump.dmp + Sequence_70a8303f...xml; logs en /tmp/repro-logs/.

### 2026-09-19 @Arggon
Review verdict (coordinator): APPROVED. PR #467 — investigacion ejemplar: repro 2/6 bajo carga con hang dump capturado (todos los threads del runner en WaitHandle, TP idle, UN solo test in-flight — familia del seam de debounce en ambas capturas independientes); diagnostico evidence-driven (starvation de maquina sobre awaits sin bound, NO paralelismo xUnit → MaxParallelThreads rechazado con datos, default/CI intactos); mitigacion opt-in validada en ambos regimenes (5.7s sin carga, abort a los 10min bajo carga); receta de diagnostico en engineering.md con el caveat del dump Full para dumpasync. Incidente de los loops declarado honestamente. Follow-up del fix de raiz (WaitAsync bound en el await del seam): fileado como task-bound-debounce-seam-await-under-load. Mergeado en dev.
