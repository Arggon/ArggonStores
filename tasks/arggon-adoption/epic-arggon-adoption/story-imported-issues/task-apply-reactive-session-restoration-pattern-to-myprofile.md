---
type: task
status: in_progress
id: task-apply-reactive-session-restoration-pattern-to-myprofile
title: Apply reactive session-restoration pattern to MyProfile
assignee: Arggon
branch: feat/task-apply-reactive-session-restoration-pattern-to-myprofile
parent: story-imported-issues
labels: [blazor, reliability]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T21:16:52.795Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-apply-reactive-session-restoration-pattern-to-myprofile
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-apply-reactive-session-restoration-pattern-to-myprofile.md
  Leaves live only under a story. id is the filename stem: task-apply-reactive-session-restoration-pattern-to-myprofile.
  CLI `arggon create task apply-reactive-session-restoration-pattern-to-myprofile` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Apply reactive session-restoration pattern to MyProfile

## Context

MyProfile.razor had the same init-time gate as MyOrders before PR #110: `OnInitializedAsync`
returns early when `!CustomerSession.IsAuthenticated`, and nothing re-runs the load if the
session restoration (refresh → /me) completes afterwards — or when the session is established
later through the inline sign-in panel (the component instance is already initialized by then).
The CustomerAuthGate re-render mitigates the visible symptom, but the page data (prefill +
addresses) never loads on those paths. MyOrders already ships the verified pattern (OnChange
subscription + single-load guard + StateHasChanged in the load finally, per the #116 smoke
lesson); this task mirrors it in MyProfile. Markup untouched (task-issue-63 label migration
preserved).

## Acceptance

- [x] MyProfile subscribes to `CustomerSession.OnChange` in `OnInitialized` and unsubscribes in `Dispose` (same pattern as MyOrders).
- [x] Single-load guard: session prefill + address list are fetched exactly once — either in `OnInitializedAsync` when already authenticated, or on the first `OnChange` when the session becomes ready (covers hard-load late restoration and inline sign-in).
- [x] `StateHasChanged()` in the address-load `finally` so an `InvokeAsync`-triggered load renders on completion, on success and error paths (PR #116 lesson).
- [x] bUnit regression tests mirroring the MyOrders composed suite: late restoration loads profile data exactly once; hard-load `TaskCompletionSource` test proves the page re-renders itself with no test-driven re-render; address fetch failure shows the error state (not stuck loading); SPA session change after first load does not reload.
- [x] `dotnet build` (root `ArggonStores.slnx`) green; `dotnet test tests/ArggonStores.Web.Tests` green.

## Notes

### 2026-09-16 @Arggon
Origen: review del coordinator de PR #110 (bug-issue-59). MyProfile.razor tiene el mismo gate de inicialización (return temprano si !IsAuthenticated antes de cargar direcciones/prefill). El fix del gate reactivo en CustomerAuthGate mitiga gran parte del síntoma (la página ahora monta solo autenticado), pero la página carece de la guardia reactiva OnChange si algún path futuro la monta antes de la restauración. Aplicar el mismo patrón MyOrders (suscripción + guardia de carga única). Nota para la spec customer-session-044: InitializeAsync setea _initialized=true ANTES del await, así que dos bootstrappers concurrentes (header + gate) pueden early-return mientras la restauración sigue en curso — es lo que hace alcanzable el race en producción.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #213: patron MyOrders post-#116 espejado completo (suscripcion OnChange + unsubscribe, guardia de carga unica, StateHasChanged en el finally de las cargas - la leccion del hang); markup de #63 intacto; 4 tests nuevos con TCS para el ordenamiento real + verificacion de validez del test (falla si se quita el StateHasChanged). Bonus real: arregla el camino de sign-in INLINE (el perfil nunca cargaba prefill/direcciones si el componente ya estaba inicializado). 1303/1303 dos corridas. Hallazgo bUnit documentado: FindAll puede devolver 0 eternamente tras continuaciones TCS - el test nuevo usa cut.Markup.
