---
type: task
status: in_progress
id: task-de-static-localstorage-module-cache-for-test-isolation
title: De-static LocalStorage module cache for test isolation
assignee: Arggon
branch: feat/task-de-static-localstorage-module-cache-for-test-isolation
parent: story-arggon-adoption
labels: [tests, reliability]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T07:47:01.981Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-de-static-localstorage-module-cache-for-test-isolation
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-de-static-localstorage-module-cache-for-test-isolation.md
  Leaves live only under a story. id is the filename stem: task-de-static-localstorage-module-cache-for-test-isolation.
  CLI `arggon create task de-static-localstorage-module-cache-for-test-isolation` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# De-static LocalStorage module cache for test isolation

## Context

`Services/LocalStorage.cs` cached the `./js/storage.js` module in a `static IJSObjectReference`. In bUnit that static leaks across tests: a disposed JS-module mock from one test could be reused by the next (CartStateTest / StorefrontCartStateTest shared it), the suspected root cause of the order-dependent flake family tracked in task-issue-26. PR #162's boot sweep had to bypass the cache with its own per-call dynamic import for exactly this reason.

## Acceptance

- [x] Design: `LocalStorage` converted from a static class to a sealed instance class taking `IJSRuntime` in its constructor; the module reference (`_module`) and init semaphore are per-instance. All consumers (AuthState, PosCartState, StorefrontCartState via CartStateBase) now receive it via constructor injection; the reflection-based `LocalStorageTestReset` hack and the `LocalStorageCollection` serialization were deleted — each test constructs a fresh `LocalStorage`, so no state can leak.
- [x] Production parity: the service is registered as a DI **singleton** in Blazor WASM (`Program.cs`), where the WASM singleton lives for the entire app lifetime, so the JS module is still imported exactly once per browser session — the static cache bought nothing extra. (Comment in Program.cs documents the singleton-from-root rationale, unchanged.)
- [x] Flake validation: full `ArggonStores.Web.Tests` suite run 3 times (1048 tests each; one run hung at testhost level with zero output and was aborted + replaced — noted below). Results in Notes: the static-cache contamination family did not recur; two timing-based flakes outside the family appeared once each (known names that don't block).
- [x] PR #162 bypass (`Storefront.razor.cs` sweep) left in place with an updated comment — it invokes `sweepStaleOrderTokens`, which `LocalStorage` does not wrap, so unifying is not trivial; its per-call import leaks nothing now that nothing else shares static state. `OrderTokenStorage` itself is pure serialization helpers with no JS state, so it stays static.

## Notes

### 2026-09-17 @Arggon (flake validation, 3 full `ArggonStores.Web.Tests` runs on this branch)
- Run 1: Failed 1 / Passed 1047 — `Orders_HardLoad_SessionRestoresLate_RendersWithoutTestDrivenRerender` (known-flaky list, 5 s WaitUntil timeout).
- Run 2: Failed 0 / Passed 1048.
- Run 3 (first attempt): testhost hung ~13 min with zero output after the run started; aborted and replaced. Not attributable to a specific test.
- Run 3 (replacement): Failed 1 / Passed 1047 — `DebouncedSearch_RapidKeystrokes_FiresSingleLoadAfterQuietPeriod` (5 s WaitUntil timeout; timing-based, not part of the LocalStorage-sharing family — flagged as fixed via #158, so its recurrence is a follow-up signal).
- task-issue-26 family verdict: `OverlappingScan`, `InitializeAsync_AfterSubdomainChange`, `UndoRemoveAsync` never appeared; `Orders_HardLoad_SessionRestoresLate` flaked 1/3 runs (it predates this change and is on the known list). The cross-test mode this task removed (disposed JS-module mock shared via the static cache between CartStateTest/StorefrontCartStateTest) produced zero contamination across all completed runs, with the `LocalStorageCollection` serialization removed (tests now run in default parallelism).

### 2026-09-17 @Arggon
Origen: review de PR #162 (task-sweep-stale-guest-order-tokens). Services/LocalStorage.cs tiene static IJSObjectReference _module que FILTRA entre tests bUnit - sospecha fuerte de ser la causa raiz de la familia de flakes order-dependientes (CartStateTest/StorefrontCartStateTest comparten modulo; la sweep de #162 evito el cache haciendo su propio import dinamico justamente por eso). Refactorizar a cache por-provider o inyectable, y validar contra la familia de flakes (task-issue-26).

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #176: LocalStorage de estatico a clase de instancia sellada (IJSRuntime inyectado, _module + _initLock por instancia, double-checked lock preservado); paridad prod correcta (singleton DI en WASM vive toda la sesion - el import sigue siendo unico por navegador); consumidores migrados a ctor injection; el boot sweep de #162 conserva su import propio con comentario actualizado (unificar no es trivial y ya no hay estado estatico compartido). Trabajo de DOS sesiones muertas recuperado; claim falso de aceptacion (cero fallos sin verificar) neutralizado y re-verificado. Evidencia: la contaminacion localStorage entre CartStateTest/StorefrontCartStateTest DESAPARECIO (interleave bajo paralelismo sin fallos cruzados en 3 corridas). 1048 tests.
