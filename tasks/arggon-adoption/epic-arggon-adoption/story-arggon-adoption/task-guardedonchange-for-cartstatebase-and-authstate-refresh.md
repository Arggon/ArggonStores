---
type: task
status: in_progress
id: task-guardedonchange-for-cartstatebase-and-authstate-refresh
title: GuardedOnChange for CartStateBase and AuthState refresh
assignee: Arggon
branch: feat/task-guardedonchange-for-cartstatebase-and-authstate-refresh
parent: story-arggon-adoption
labels: [reliability]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T20:31:00.565Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-guardedonchange-for-cartstatebase-and-authstate-refresh
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-guardedonchange-for-cartstatebase-and-authstate-refresh.md
  Leaves live only under a story. id is the filename stem: task-guardedonchange-for-cartstatebase-and-authstate-refresh.
  CLI `arggon create task guardedonchange-for-cartstatebase-and-authstate-refresh` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# GuardedOnChange for CartStateBase and AuthState refresh

## Context

PR #102 review follow-up: `GuardedOnChange` isolates subscribers one by one (GetInvocationList + per-handler try/catch), but `CartStateBase.NotifyStateChanged` still wrapped the whole `OnChange?.Invoke()` in a single try/catch, so a throwing EARLY subscriber still blocked later ones; `AuthState.OnRefreshNeeded` (silent-refresh hooks: broadcast "logged-in" relay + refresh timer) remained unguarded.

## Acceptance

- [x] `CartStateBase.NotifyStateChanged` delegates to `GuardedOnChange.Invoke(OnChange, Logger, "Cart state")` — per-subscriber isolation; a throwing early subscriber no longer blocks later ones; the spec-105-pinned "Cart state OnChange subscriber threw" log message is preserved
- [x] `AuthState.OnRefreshNeeded` fires through `GuardedOnChange` (source "AuthState") at both sites: the broadcast `logged-in` relay in `InitializeAsync` and the `ScheduleRefresh` timer callback
- [x] Tests: `PosCartState_ThrowingEarlySubscriber_DoesNotPreventLaterSubscribersOrBreakMutation`, `PosCartState_ThrowingSubscriber_LogsAtDebugLevel`, `AuthState_OnRefreshNeeded_ThrowingHandler_DoesNotPreventCoSubscribersOrBreakInvoker` added to `OnChangeSubscriberIsolationTest`; existing isolation tests unchanged and green
- [x] `spec-state-container-error-isolation-105` updated in the same PR: known-gap note closed (all listed containers now guarded), synopsis pins per-subscriber semantics with a new "Subscribers after the faulty one are still notified" scenario; `arggon spec validate` clean
- [x] Verify: `dotnet build ArggonStores.slnx` → 0 errors; `dotnet test tests/ArggonStores.Web.Tests` → 1291 passed, only the known `DebouncedSearch_RapidKeystrokes_*` debounce flakes failed and pass on isolated rerun; `OnChangeSubscriberIsolationTest` filter → 9/9 green

## Notes

### 2026-09-16 @Arggon
Origen: review del coordinator de PR #102 (bug-unguarded-onchange-invocations-break-co-subscribers). GuardedOnChange aísla por suscriptor (GetInvocationList + try/catch por handler); CartStateBase en cambio envuelve el OnChange?.Invoke() completo en un solo try/catch, así que un suscriptor temprano que lanza sigue bloqueando a los demás. Migrar CartStateBase.NotifyStateChanged al helper (mejora pura, cuidado con la superficie de verificación de spec-state-container-error-isolation-105) y cubrir AuthState.OnRefreshNeeded que quedó sin guardar.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #207: CartStateBase delega en GuardedOnChange (upgrade puro: suscriptor temprano que lanza ya no bloquea a los demas - el spec-105 NO pineaba semantica whole-invoke, su synopsis ya pedia aislamiento por suscriptor; spec actualizada in-PR eliminando la nota de gap y pineando la semantica); AuthState.OnRefreshNeeded en sus 2 sitios via NotifyRefreshNeeded. 3 tests nuevos (incl. relay por IBroadcastChannelService con seam IAuthStateTokenMutator). 1291 pasados + 2 flakes conocidos de debounce. Hallazgo menor: doc comment de GuardedOnChange quedo al reves (trivial).
