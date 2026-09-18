---
type: task
status: in_progress
id: task-port-deterministic-debounce-seam-to-saleshistorypagetest
title: Port deterministic debounce seam to SalesHistoryPageTest
assignee: Arggon
branch: feat/task-port-deterministic-debounce-seam-to-saleshistorypagetest
parent: story-imported-issues
labels: [tests]
created: "2026-09-17"
updated: "2026-09-18"
claimed_at: "2026-09-18T03:48:37.466Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-port-deterministic-debounce-seam-to-saleshistorypagetest
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-port-deterministic-debounce-seam-to-saleshistorypagetest.md
  Leaves live only under a story. id is the filename stem: task-port-deterministic-debounce-seam-to-saleshistorypagetest.
  CLI `arggon create task port-deterministic-debounce-seam-to-saleshistorypagetest` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Port deterministic debounce seam to SalesHistoryPageTest

## Context

SalesHistoryPageTest.DebouncedSearch_RapidKeystrokes_FiresSingleLoadAfterQuietPeriod
flakes under full-suite parallel load: after advancing the FakeTimeProvider it
polled the mock with `WaitUntil.WaitUntilAsync` (5 s wall-clock), which raced the
thread pool under load (2 of 4 full runs failed, evidence in task-issue-26
comments, 2026-09-17). The deterministic precedent is Storefront's debounce
(PR #158 / bug-debouncedsearch-bunit-test-is-flaky-under-load), already ported to
Inventory (PR #216 / task-port-deterministic-debounce-seam-to-inventorypagetest):
production exposes an internal seam `SearchDebounceTaskForTests` (InternalsVisibleTo
already present) and the test awaits the task to quiescence instead of polling.
SalesHistory's debounce was already ported to Task.Delay+TimeProvider+CTS
(task-replace-remaining-systemtimerstimer-debounces); it only lacked the same seam
and await-the-task test pattern.

## Acceptance

- [x] `SalesHistory` exposes the internal test seam `SearchDebounceTaskForTests` (same shape as Storefront/Inventory: internal property exposing the pending debounce task, completed only after `InvokeAsync(LoadData)` ran).
- [x] `SalesHistoryPageTest.DebouncedSearch_RapidKeystrokes_FiresSingleLoadAfterQuietPeriod` awaits the seam (FakeTimeProvider advance + `await debounceTask`) instead of wall-clock `WaitUntil.WaitUntilAsync`.
- [x] `SalesHistoryPageTest.DebouncedSearch_DisposedMidDebounce_NoFetchAfterDispose` awaits the seam to quiescence instead of a bare `Task.Yield`.
- [x] Filtered runs green 5x consecutively: `dotnet test tests/ArggonStores.Web.Tests --filter "FullyQualifiedName~SalesHistoryPageTest"` → 14/14 passed on five consecutive runs.
- [x] Full suite green: `dotnet test tests/ArggonStores.Web.Tests` → 1322/1322 passed.
- [x] Root `dotnet build` green (0 errors).

## Notes

### 2026-09-17 @Arggon
Origen: investigacion de task-issue-26 (4 corridas: unico flake restante = SalesHistoryPageTest.DebouncedSearch_RapidKeystrokes, poll de wall-clock de 5s que muere bajo carga; 2/4 corridas fallaron). Fix: porte el seam SearchDebounceTaskForTests a SalesHistory.razor (como #158 Storefront y #216 Inventory) y reescribir los 2 tests DebouncedSearch awaiting el task. task-port-deterministic-debounce-seam-to-inventorypagetest (#216) es el precedente exacto y NO cubre SalesHistory.

### 2026-09-18 @Arggon
Fix aplicado: porte el seam SearchDebounceTaskForTests a SalesHistory.razor (patrón exacto de #158 Storefront / #216 Inventory): searchDebounceTask trackea RunDebouncedSearchLoadAsync y la propiedad interna lo expone (InternalsVisibleTo ya presente). Reescribí los 2 tests DebouncedSearch de SalesHistoryPageTest para awaitear el task tras fakeTime.Advance — sin WaitUntil.WaitUntilAsync de 5s ni Task.Yield en el camino crítico; FakeTimeProvider se mantiene. Aceptación completada en el md del ítem. Verificación: SalesHistoryPageTest filtrado 14/14 en 5 corridas consecutivas; suite Web completa 1322/1322; dotnet build raíz verde (0 errores). Commit 565e6298.

### 2026-09-18 @Arggon
Review verdict (coordinator): APPROVED. PR #434 — seam idéntico al patrón Storefront/Inventory (referencia retenida en vez de discard, cero cambio de comportamiento); tests capturan el task post-Advance correctamente; DisposedMidDebounce endurecido con await a quiescencia. Verificación: 14/14 x5 corridas filtradas + suite completa 1322/1322 + build verde. Mergeado en dev (merge commit).
