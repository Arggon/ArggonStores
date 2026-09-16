---
type: bug
status: done
id: bug-myorders-hard-load-still-stuck-after-session-restore
title: MyOrders hard load still stuck after session restore
assignee: Arggon
branch: fix/bug-myorders-hard-load-still-stuck-after-session-restore
parent: story-imported-issues
labels: [blazor, reliability]
created: "2026-09-16"
updated: "2026-09-16"
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/bug-myorders-hard-load-still-stuck-after-session-restore.md
  Leaves live only under a story. id is the filename stem: bug-myorders-hard-load-still-stuck-after-session-restore.
  CLI `arggon create bug myorders-hard-load-still-stuck-after-session-restore` adds the bug- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# MyOrders hard load still stuck after session restore

## Context

Hard full-page load on `/account/orders`: the network sequence completes (antiforgery → refresh 200 → /me 200 → orders 200) but the DOM stays on `data-testid=orders-loading` forever, no console errors; SPA nav afterwards works.

**Root cause:** `MyOrders.OnSessionChanged` triggers the load via `_ = InvokeAsync(LoadFirstPageAsync)`. Blazor's `InvokeAsync` runs the delegate on the dispatcher but never triggers a re-render. `LoadPageAsync` mutated `isLoading`/`orders` without calling `StateHasChanged`, so once the in-flight fetch completed there was nothing left to paint the new state — the DOM kept the markup painted by the gate's earlier `InvokeAsync(StateHasChanged)` re-render ("Cargando pedidos..."). The #110 bUnit test did not catch this because (a) `WaitForAssertion` re-renders on every poll, masking missing renders, and (b) Moq's `ReturnsAsync` completes the fetch synchronously, hiding the browser's real interleaving (load starts → suspends on network → gate re-render paints loading → fetch finishes with no render).

## Acceptance

- [x] Composed bUnit test reproduces the hard-load stuck state: `Orders_HardLoad_SessionRestoresLate_RendersWithoutTestDrivenRerender` renders MyOrders (which composes CustomerAuthGate inside it), flips the session mock IsAuthenticated false→true with OnChange AFTER init, uses an in-flight TaskCompletionSource so the fetch completes asynchronously like real network, and asserts the DOM leaves the loading state with no test-driven re-render. RED before the fix (row never rendered, timeout), GREEN after.
- [x] Fetch-failure test: `Orders_FetchFails_ShowsErrorState_NotStuckLoading` asserts the error state renders and loading clears on a structured failure.
- [x] Fix: `MyOrders.LoadPageAsync` finally block calls `StateHasChanged()` after clearing `isLoading` — clears the loader with a render on every path (success, empty, and error), for every trigger (async init, button click, late session restore via OnChange/InvokeAsync).
- [x] All existing #110 tests still pass; full `tests/ArggonStores.Web.Tests` green (847/847); root `dotnet build` green.
- [x] No changes to `CustomerSessionState` or `CustomerHttpService` (read-only per task).

## Notes

### 2026-09-16 @Arggon
Origen: smoke E2E delegado post-merge de bug-issue-59 (PR #110 ya mergeado). Repro 4/4: hard load en /account/orders (y F5 in-place) → secuencia de red completa y correcta (antiforgery → POST /api/account/refresh 200 → /api/account/me 200 → GET /api/account/orders 200) pero el DOM queda en data-testid=orders-loading indefinidamente; sin errores de consola; SPA nav posterior funciona. El fix mergeado (suscripción OnChange + hasLoadedFirstPage) ejecuta el fetch pero el estado isLoading nunca re-renderiza en este path. Sospecha principal: el test bUnit de #110 renderiza MyOrders standalone y no la composición real CustomerAuthGate > MyOrders (el gate remonta/el orden de init difiere). Pasos del smoke: login de cliente → SPA OK → hard load → stuck. Screenshots /tmp/smoke-s2-*.png. Aceptación sugerida: test bUnit compuesto (gate+página) que reproduzca el hard-load, fix, y smoke repetido PASS.

### 2026-09-16 @Arggon
Review verdict (coordinator): APPROVED. PR #116: causa raíz precisa — InvokeAsync ejecuta el delegate pero NUNCA re-renderiza al completar; LoadPageAsync mutaba isLoading/órdenes sin StateHasChanged, y el test de #110 lo enmascaraba (WaitForAssertion re-renderiza por poll + ReturnsAsync síncrono colapsa el interleaving). Fix: StateHasChanged() en el finally (todos los paths y triggers). Test compuesto con TaskCompletionSource reproduce el hard-load real, rojo→verde. 847/847. Smoke de verificación en curso por el coordinador.

### 2026-09-16 @Arggon
Verificación E2E post-fix (smoke delegado re-run, PASS): dev @ d4f44e5 con el fix de PR #116 — 5/5 hard loads (3x goto, 1x F5 in-place, 1x clean con +8s de estabilidad) resuelven al estado vacío en 1.7-6.5s con cadena completa 200 (antiforgery → refresh → /me → orders); 'Cargando pedidos...' nunca quedó colgado. SPA control sin cambios. Evidencia: /tmp/smoke-re-s2-*.png. Nota operacional: los 429 observados durante el test agresivo son el AntiforgeryPolicy (10/60s, PR #118) funcionando — el gate de login aparece correctamente; presupuestos razonables para uso real, monitorear si telemetría muestra 429 en recargas rápidas (~3 reqs antiforgery por hard load).
