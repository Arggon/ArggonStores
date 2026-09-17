---
type: task
status: in_progress
id: task-issue-29
title: "issue #29: Web: inyectar TimeProvider en StorefrontCartAside para cooldown del retry sin reflection en tests"
assignee: Arggon
branch: feat/task-issue-29
parent: story-imported-issues
labels: [enhancement]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T15:05:50.727Z"
issue: 29
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-29
---
## Problema

El cooldown (1.5s, leading-edge) del botón "Reintentar" del carrito (implementado en #292 / PR #386) usa `DateTime.UtcNow` directo en `StorefrontCartAside.razor.cs`. Como ningún componente del repo inyecta un clock, el test `StorefrontCartAsideRetryTest` manipula el campo privado `_lastRetrySyncAttemptUtc` vía reflection para ser determinista.

Consecuencias: acoplamiento del test al nombre del campo (un rename lo rompe en runtime), fragilidad ante clock skew/backwards, y testabilidad subóptima.

## Propuesta

- Inyectar `TimeProvider` (o `Func<DateTime>`) en `StorefrontCartAside` y usar `FakeTimeProvider` en los tests, eliminando la reflection.
- Evaluar `Environment.TickCount64`/`Stopwatch` como base del cooldown si se prefiere evitar `DateTime` (robusto ante cambios de reloj).

## Contexto

Nit menor del code review de #292; deuda consciente documentada en `design.md` del change archivado `2026-09-11-disable-cart-retry-sync-button`.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #29

## Acceptance

**Gap analysis outcome (2026-09-17): partially covered by earlier merges; the
retry-cooldown remainder is completed in this branch.**

- PR #137 gave `StorefrontCartAside` a nullable `[Parameter] TimeProvider` with
  `TimeProvider.System` fallback, but used it **only** for the undo-offer timer
  (task-issue-28). PR #141 added the state-level rate-limit backoff
  (`TryGetCartRateLimitDelay`/`ApplyRateLimitBackoff`) with its own
  `TimeProvider`. Neither touched the retry cooldown: `HandleCartRetrySync` still
  read `DateTime.UtcNow` directly, and `StorefrontCartAsideRetryTest` still
  stamped `_lastRetrySyncAttemptUtc` via **reflection**. PR #161's
  `AddTimeProvider()` helper existed but was not used by the retry tests.
- Completed here (branch `feat/task-issue-29`):
  - `HandleCartRetrySync` now reads the injected `TimeProvider`
    (`(TimeProvider ?? TimeProvider.System).GetUtcNow()`); the last-attempt stamp
    became `DateTimeOffset`. No new parameters — the undo-timer parameter now
    serves both windows.
  - `StorefrontCartAsideRetryTest` drives the cooldown with a `FakeTimeProvider`
    passed as the `TimeProvider` parameter: `System.Reflection` and the
    `SetLastRetryAttemptUtc` helper are removed; tests click → advance the fake
    clock → click. Added a deterministic boundary test (click exactly at 1.5s
    passes; strict `<` comparison).
  - `Environment.TickCount64`/`Stopwatch` evaluated and **not** taken: the
    cooldown compares two reads of one clock, and `TimeProvider` keeps a single
    injectable time abstraction consistent with the undo timer and the state's
    rate-limit backoff (both advance under the same fake in tests);
    `TickCount64` is not reachable through that abstraction and would add a
    second, non-injectable time source.
- Verification: `dotnet build ArggonStores.slnx` succeeded (0 errors);
  `dotnet test tests/ArggonStores.Web.Tests` → 1187 passed, 2 failed
  (`SalesHistoryPageTest` debounce / `AccountPagesTest` timeouts — known flake
  family); isolated rerun of
  `StorefrontCartAsideRetryTest|SalesHistoryPageTest|AccountPagesTest` → 42/42
  passed. `dotnet format --verify-no-changes` clean on the changed files.

### 2026-09-17 @Arggon
Gap analysis: item was PARTIALLY covered (PR #137 injected TimeProvider for the undo timer only; PR #141 covered the state rate-limit window; PR #161 added AddTimeProvider but the aside reads the clock via [Parameter]). Remaining gap closed on feat/task-issue-29 (PR #186): HandleCartRetrySync now reads (TimeProvider ?? TimeProvider.System).GetUtcNow() and StorefrontCartAsideRetryTest drives the 1.5s cooldown with FakeTimeProvider — reflection on _lastRetrySyncAttemptUtc removed, deterministic boundary test added. TickCount64/Stopwatch declined (single time abstraction, consistent with state backoff). Verified: build 0 errors; Web.Tests 1187 passed + 2 known-flake timeouts (SalesHistoryPageTest/AccountPagesTest) that pass isolated 42/42; dotnet format clean; validate ok.

### handoff 2026-09-17 @Arggon — next: Coordinator: code-review PR #186 (merge-merge, not squash — tracker-carrying). Smoke gate: component behavior change is UI-adjacent but behavior-neutral at runtime under TimeProvider.System; docs-onl…
- branch: feat/task-issue-29

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #186: gap analysis correcta - #137 cubrio el undo timer, #141 la ventana de rate-limit a nivel estado, y lo que quedaba era exactamente el pedido del item: HandleCartRetrySync leia DateTime.UtcNow y el test estampaba _lastRetrySyncAttemptUtc por REFLECTION. Ahora lee (TimeProvider ?? System).GetUtcNow() y el test usa FakeTimeProvider como parametro (System.Reflection eliminado) + test de boundary determinista. TickCount64 evaluado y rechazado con documentacion. Sobre el smoke sugerido: la cobertura bUnit determinista cubre el riesgo; el cooldown es un gating de 1.5s de baja superficie.
