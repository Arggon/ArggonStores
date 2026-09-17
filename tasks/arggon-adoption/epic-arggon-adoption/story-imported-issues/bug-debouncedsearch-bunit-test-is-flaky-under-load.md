---
type: bug
status: in_progress
id: bug-debouncedsearch-bunit-test-is-flaky-under-load
title: DebouncedSearch bUnit test is flaky under load
assignee: Arggon
parent: story-imported-issues
labels: [tests]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T05:18:54.843Z"
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/bug-debouncedsearch-bunit-test-is-flaky-under-load.md
  Leaves live only under a story. id is the filename stem: bug-debouncedsearch-bunit-test-is-flaky-under-load.
  CLI `arggon create bug debouncedsearch-bunit-test-is-flaky-under-load` adds the bug- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# DebouncedSearch bUnit test is flaky under load

## Context

Test bUnit `DebouncedSearch_RapidKeystrokes_FiresSingleLoadAfterQuietPeriod` (PR #140/task-issue-56): TimeoutException en la espera de 5s bajo carga paralela de la suite completa; pasa aislado. Causa raíz: tras `FakeTimeProvider.Advance`, la continuación asíncrona del `Task.Delay` + `InvokeAsync(LoadProducts)` necesitan varios turns de dispatcher/hilo del pool; el polling de pared (`WaitUntil.WaitUntilAsync` contra el mock con presupuesto acotado) perdía esa carrera cuando el pool estaba saturado por el resto de la suite.

Fix (este branch): espera determinista por construcción — el test espera la propia tarea de debounce del componente (`Storefront.SearchDebounceTaskForTests`, seam `internal` vía el `InternalsVisibleTo` ya existente en el csproj de Web). `RunDebouncedSearchLoadAsync` solo completa después de que `InvokeAsync(LoadProducts)` haya ejecutado el fetch, y `LoadProducts` registra la invocación del mock sincrónicamente antes de su primer `await`, así que `await debounceTask` implica `CountProductCalls(...) == 1` sin ningún reloj de pared. El test hermano `DebouncedSearch_DisposedMidDebounce_NoFetchAfterDispose` compartía el patrón frágil (`Task.Yield` suelto) y se endureció igual.

## Acceptance

- [x] Rediseño determinista del timing: sin polling de pared; se espera la tarea de debounce expuesta (ver Context).
- [x] Evidencia: 3 corridas completas de `ArggonStores.Web.Tests` sobre el branch (tras merge de origin/dev): Run 1 — Failed: 0, Passed: 1008. Run 2 — Failed: 0, Passed: 1008. Run 3 — Failed: 0, Passed: 1008. `DebouncedSearch_RapidKeystrokes_FiresSingleLoadAfterQuietPeriod` verde en las 3 corridas; fallo cero en toda la suite (incluye los otros tests históricamente order-dependent). `dotnet build` raíz verde.
- [x] El rediseño elimina la carrera por construcción: no hay reloj de pared en el camino de la aserción, así que el timeout de 5s no puede volver a perder la carrera bajo carga.

## Notes

### 2026-09-17 @Arggon
Origen: 4 observaciones independientes del mismo test (DebouncedSearch_RapidKeystrokes_FiresSingleLoadAfterQuietPeriod, mergeado en PR #140/task-issue-56): falló en corrida completa del worktree de PR #143, en suites de los agentes de PRs #146/#148 (uno lo verificó fallando en dev baseline), y 1/3 en aislamiento sobre dev limpio (timeout de 5s; luego pasa 2/2). Síntoma: WaitFor/timeout de 5s pierde la carrera con la continuación asíncrona del Task.Delay bajo carga. Sospecha: el patrón de polling no determinista con reloj fake; el propio agente de #140 documentó que la continuación es asíncrona y usó WaitUntilAsync en otros asserts. Aceptación: test verde en 10/10 corridas completas (o rediseño determinista del timing).

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #158: causa raíz exacta — tras FakeTimeProvider.Advance la continuación de Task.Delay + InvokeAsync(LoadProducts) necesitan turns del dispatcher; el polling del test con presupuesto de wall-clock perdía la carrera bajo saturación del thread pool. Fix: seam interno SearchDebounceTaskForTests (InternalsVisibleTo ya presente) — el test espera el task, que solo completa tras ejecutar la carga: determinista por construcción. El trabajo de la sesión interrumpida estaba completo y se verificó+documentó. Evidencia: 3 corridas completas 1008/1008 sin UN fallo (incluida la familia de flakes conocida).

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #158: causa raiz exacta - tras FakeTimeProvider.Advance la continuacion de Task.Delay + InvokeAsync(LoadProducts) necesitan turns del dispatcher; el polling del test con presupuesto de wall-clock perdio la carrera bajo saturacion del thread pool. Fix: seam interno SearchDebounceTaskForTests (InternalsVisibleTo ya presente) - el test espera el task, que solo completa tras ejecutar la carga: determinista por construccion. Evidencia: 3 corridas completas 1008/1008 sin un fallo (incluida la familia de flakes conocida).
