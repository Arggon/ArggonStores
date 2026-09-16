---
type: bug
status: in_progress
id: bug-unguarded-onchange-invocations-break-co-subscribers
title: Unguarded OnChange invocations break co-subscribers
assignee: Arggon
branch: fix/bug-unguarded-onchange-invocations-break-co-subscribers
parent: story-arggon-adoption
labels: [reliability]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T19:59:02.282Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-bug-unguarded-onchange-invocations-break-co-subscribers
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/bug-unguarded-onchange-invocations-break-co-subscribers.md
  Leaves live only under a story. id is the filename stem: bug-unguarded-onchange-invocations-break-co-subscribers.
  CLI `arggon create bug unguarded-onchange-invocations-break-co-subscribers` adds the bug- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Unguarded OnChange invocations break co-subscribers

## Context

<!-- What went wrong / how to reproduce. -->

## Acceptance

- [x] Extracted shared guarded-notification helper `GuardedOnChange` (src/blazor/ArggonStores.Web/Services/GuardedOnChange.cs): per-subscriber try/catch via `GetInvocationList()`, faults logged at Debug level ("{Source} OnChange subscriber threw"), never propagated to the mutator — same pattern/convention as `CartStateBase.NotifyStateChanged` (spec state-container-error-isolation-105).
- [x] `AuthState.NotifyStateChanged` routes through `GuardedOnChange.Invoke` — throwing subscriber isolated; test `AuthState_ThrowingSubscriber_DoesNotPreventCoSubscribersOrBreakInvoker`.
- [x] `CustomerSessionState` (InitializeAsync, ApplySignIn, UpdateCustomer) routes through `GuardedOnChange.Invoke` — tests `CustomerSessionState_ThrowingSubscriber_*` and `CustomerSessionState_UpdateCustomer_*`.
- [x] `ToastService` (Show, Dismiss) routes through `GuardedOnChange.Invoke`; ctor accepts optional `ILogger` (null logger fallback keeps existing call sites/tests working) — tests `ToastService_ThrowingSubscriber_*`, `ToastService_Dismiss_*`, plus Debug-level log verification test.
- [x] `dotnet build` green at root; `dotnet test tests/ArggonStores.Web.Tests` — 824/824 passed (6 new).

## Notes

### 2026-09-16 @Arggon
Origen: ola W09 (task-refactor-specs-w09-inventory-dashboard, PR #97). `AuthState`, `CustomerSessionState` y `ToastService` invocan `OnChange?.Invoke()` sin try/catch por suscriptor: una excepción de un subscriber rompe a los demás y al llamador. `spec-state-container-error-isolation-105` quedó scoped a los contenedores de carrito (que sí aíslan, verificado). Aplicar el mismo patrón de aislamiento a los tres servicios + tests.

### 2026-09-16 @Arggon
Review verdict (coordinator): APPROVED. PR #102 revisado como lead architect: helper GuardedOnChange con aislamiento por suscriptor (GetInvocationList + try/catch por handler, log Debug con convención de CartStateBase), aplicado a AuthState/CustomerSessionState/ToastService sin tocar call sites existentes (ILogger opcional con fallback NullLogger). 824/824 Web.Tests. Merge por merge-commit. Follow-ups archivados: unificar CartStateBase.NotifyStateChanged + AuthState.OnRefreshNeeded vía GuardedOnChange.
