---
type: task
status: in_progress
id: task-issue-79
title: "issue #79: Blazor: extraer helper reutilizable para patrón pending-focus + FocusAsync en OnAfterRenderAsync"
assignee: Arggon
branch: feat/task-issue-79
parent: story-imported-issues
labels: [blazor, refactor]
created: "2026-09-16"
updated: "2026-09-18"
claimed_at: "2026-09-18T17:22:08.915Z"
issue: 79
worktree_path: /home/arggon/Projects/ArggonStores-task-issue-79
---
### Contexto
Follow-up del code review de #269 (PR #312). El patrón "flag pendiente + `FocusAsync()` en `OnAfterRenderAsync`" ya se repite en 4 lugares (modales de Inventory y Storefront checkout). Es aceptable bajo YAGNI porque los disparadores difieren, pero si aparece un 5.º caso conviene extraer un helper (p. ej. `FocusOnRender.razor` o extensión sobre `ElementReference`).

### Criterio
- [x] Al 5.º uso del patrón, extraer y migrar los existentes.
- [x] Mantener el reset del flag antes del `await` (evita doble invocación).

### Acceptance
- [x] Helper created: `src/blazor/ArggonStores.Web/Helpers/PendingFocus.cs` — flag-owning state object (`Request()` at the trigger, `RunAsync(...)` in `OnAfterRenderAsync`) whose flag resets BEFORE the focus action is awaited. A state object was chosen over the suggested `FocusOnRender.razor` component because the nine call sites focus heterogeneous targets (raw input refs, an `Input` component ref, a stepper's exposed element) with differing triggers; the object collapses only the repeated `OnAfterRenderAsync` boilerplate while keeping triggers visible.
- [x] All 9 pattern sites migrated: CashMovementModal, OpenShiftModal, CheckoutPaymentModal, CloseShiftScreen, StorefrontCheckout, UnitProductModal, InventoryPrice/Stock/DescriptionModal (null guards on component/stepper refs and the focus-and-select interop preserved).
- [x] Reset-before-await preserved (helper contract pinned by `tests/ArggonStores.Web.Tests/Helpers/PendingFocusTest.cs`, including the re-entry-during-focus scenario).
- [x] Suite green: `dotnet test tests/ArggonStores.Web.Tests` — 1363 passed / 0 failed, including the existing focus tests (StorefrontCheckoutFocusTest, StorefrontCheckoutTest, InventoryPageTest).

Labels: refactor, blazor

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #79

### 2026-09-18 @Arggon
Implemented in feat/task-issue-79 (PR to dev). Extracted PendingFocus (Helpers/PendingFocus.cs): a flag-owning state object — Request() at the trigger, RunAsync(element) / RunAsync(Func<Task>) in OnAfterRenderAsync — instead of the suggested FocusOnRender.razor component, because the 9 call sites focus heterogeneous targets (raw input refs, CheckoutPaymentModal's Input component ref, UnitProductModal's stepper element) with differing triggers (Show/ShowPayIn/ShowPayOut, SelectCash, OnParametersSet, first-render mount); the state object collapses only the repeated OnAfterRenderAsync boilerplate and keeps triggers visible. Reset-before-await preserved at every site and pinned by PendingFocusTest (including a re-entry-during-focus case). All 9 sites migrated in 4 incremental commits: cash modals (CashMovementModal, OpenShiftModal, CloseShiftScreen, CheckoutPaymentModal), storefront/POS (StorefrontCheckout via PendingFocus.Requested() to keep first-render focus, UnitProductModal), and inventory modals (Price/Stock/Description, focus-and-select interop preserved). Null guards on component/stepper refs kept verbatim. Suite: dotnet test tests/ArggonStores.Web.Tests = 1363 passed / 0 failed (StorefrontCheckoutFocusTest, StorefrontCheckoutTest, InventoryPageTest focus assertions all green). Acceptance checklist ticked in the item body. No GitHub issues opened; no status change (review pending).

### 2026-09-18 @Arggon
Review verdict (coordinator): APPROVED. PR #440 — PendingFocus como objeto (decisión correcta: blancos heterogéneos y disparadores visibles; un componente declarativo habría reestructurado markup sin ganar nada); reset-antes-de-await centralizado (mejor que 9 copias con riesgo de drift); 9/9 sitios migrados con null-guards y estado inicial preservados (Requested()); patrón legacy eliminado (grep vacío); suite 1363/1363. Mergeado en dev. Issue GH #314 cerrado.
