---
type: task
status: in_progress
id: task-port-deterministic-debounce-seam-to-inventorypagetest
title: Port deterministic debounce seam to InventoryPageTest
assignee: Arggon
branch: feat/task-port-deterministic-debounce-seam-to-inventorypagetest
parent: story-arggon-adoption
labels: [tests]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T23:22:05.318Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-port-deterministic-debounce-seam-to-inventorypagetest
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-port-deterministic-debounce-seam-to-inventorypagetest.md
  Leaves live only under a story. id is the filename stem: task-port-deterministic-debounce-seam-to-inventorypagetest.
  CLI `arggon create task port-deterministic-debounce-seam-to-inventorypagetest` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Port deterministic debounce seam to InventoryPageTest

## Context

InventoryPageTest.DebouncedSearch_RapidKeystrokes_FiresSingleLoadAfterQuietPeriod
flakes under full-suite parallel load: after advancing the FakeTimeProvider it
polled the mock with `WaitUntil.WaitUntilAsync` (5 s wall-clock), which raced the
thread pool (seen in PRs #187, #205, #206). The deterministic precedent is
Storefront's debounce (PR #158 / bug-debouncedsearch-bunit-test-is-flaky-under-load):
production exposes an internal seam `SearchDebounceTaskForTests` (InternalsVisibleTo
already present) and the test awaits the task to quiescence instead of polling.
Inventory's debounce was already ported to Task.Delay+TimeProvider+CTS (PR #159);
it only lacked the same seam and await-the-task test pattern.

## Acceptance

- [x] `Inventory` exposes the internal test seam `SearchDebounceTaskForTests` (same shape as Storefront: internal property exposing the pending debounce task, completed only after `InvokeAsync(LoadProducts)` ran).
- [x] `InventoryPageTest.DebouncedSearch_RapidKeystrokes_FiresSingleLoadAfterQuietPeriod` awaits the seam (FakeTimeProvider advance + `await debounceTask`) instead of wall-clock `WaitUntil.WaitUntilAsync`.
- [x] `InventoryPageTest.DebouncedSearch_DisposedMidDebounce_NoFetchAfterDispose` awaits the seam to quiescence instead of a bare `Task.Yield`.
- [x] Filtered run green: `dotnet test tests/ArggonStores.Web.Tests --filter "FullyQualifiedName~InventoryPageTest"` → 24/24 passed.
- [x] Full suite green twice: `dotnet test tests/ArggonStores.Web.Tests` → 1311/1311 passed on two consecutive runs; no flake observed.
- [x] Root `dotnet build` green (0 errors).

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #187 (task-issue-10). InventoryPageTest.DebouncedSearch_RapidKeystrokes usa polling de wall-clock (WaitUntil.WaitUntilAsync, 5s) en vez del seam determinista SearchDebounceTaskForTests que #158ponce en Storefront - flaqueo 1 vez aislado y 1 en suite, y paso en ambas. Portar el seam (o el patron await-el-task) al test de Inventory; ya existe precedenta completa.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #216: seam SearchDebounceTaskForTests espejando #158 exactamente (task privada + propiedad internal); ambos tests DebouncedSearch reescritos a await-el-task (el DisposedMidDebounce tambien salia de Task.Yield pelado). 24/24 filtrado + 2 suites completas 1311/1311 sin flakes. Hallazgo relayado: SalesHistoryPageTest necesita el mismo tratamiento (archivado en task-port-deterministic-debounce-seam-to-saleshistorypagetest, que es justo el flake restante de la investigacion de task-issue-26).
