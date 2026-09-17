---
type: bug
status: in_progress
id: bug-myprofile-hard-load-never-loads-profile-data
title: MyProfile hard load never loads profile data
assignee: Arggon
branch: fix/bug-myprofile-hard-load-never-loads-profile-data
parent: story-imported-issues
labels: [blazor, bug]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T22:23:13.767Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-bug-myprofile-hard-load-never-loads-profile-data
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/bug-myprofile-hard-load-never-loads-profile-data.md
  Leaves live only under a story. id is the filename stem: bug-myprofile-hard-load-never-loads-profile-data.
  CLI `arggon create bug myprofile-hard-load-never-loads-profile-data` adds the bug- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# MyProfile hard load never loads profile data

## Context

<!-- What went wrong / how to reproduce. -->

## Acceptance

- [x] Root cause identified with the precise hard-load ordering, traced in a real browser with an instrumented build (see Notes 2026-09-17 second entry).
- [x] Real-browser verification on the current (post-#213) build: hard load on /account/profile with a valid session renders the prefill, issues exactly one GET /api/account/addresses and leaves the loading state on its own. 4/4 passes (1 instrumented trace + 2 unthrottled + 1 throttled 4x CPU / 150ms latency / 1.5 Mbps).
- [x] Control experiment: serving the pre-#213 MyProfile binary under the same harness reproduces the smoke symptom deterministically (name empty, "Cargando direcciones..." forever, zero address requests, only layout+gate notified) — the smoke ran against a stale pre-#213 stack, not against #213's code.
- [x] Regression tests added for the real interleavings the #213 suite did not compose: gate-driven restoration completing off the renderer sync context (network continuation), and restoration completing during gate bootstrap (subscription ordering contract). Both assert exactly-once loading and no test-driven re-render.
- [x] Full `tests/ArggonStores.Web.Tests` suite green: 1311/1311. Root `dotnet build` clean.
- [x] No production code change required: MyProfile already subscribes synchronously in `OnInitialized` before any await and evaluates state after (same working shape as MyOrders). Follow-up for the coordinator: restart/refresh the aspire stack (Web binaries on :8080 predate #213) and re-smoke.

## Notes

### 2026-09-17 @Arggon
Origen: smoke E2E delegado post-merge de PR #213 (task-apply-reactive-session-restoration-pattern-to-myprofile). FAIL repro 3/3: hard load en /account/profile con sesion valida - la restauracion completa (antiforgery -> refresh -> /me, todo 200) y el contenido autenticado renderiza (header con nombre/email), pero Nombre completo vacio, Direcciones atascado en 'Cargando direcciones...' 30+s y CERO requests de datos (GET addresses = 0). Sin errores de consola. SPA navigate away-and-back recupera perfectamente (1 GET, prefill ok) - la guardia single-load funciona; el trigger reactivo (OnChange -> LoadProfileDataAsync) nunca produce el fetch en el browser real. Diferencia sospechada vs MyOrders (que SI funciona en hard load): orden de inicializacion - si MyProfile subscribe OnChange DESPUES de await de restauracion (o el OnChange ya disparo antes de la suscripcion), la notificacion se pierde; MyOrders subscribe primero y chequea despues. Los tests bUnit de #213 no lo reproducen (interleaving del dispatcher real distinto). Evidencia: /tmp/smoke-r2-*.png, logs myprofile-hardload*.log. Patron de fix: suscribir sincronicamente en OnInitialized ANTES de cualquier await, luego chequear estado actual (o esperar el readiness de la sesion).

### 2026-09-17 @Arggon
Root cause: the failing smoke ran against a STALE build. The aspire stack serving :8080 was started 17:32 local with a 17:24 build of the Web project, while PR #213 (commit 20aa6959, reactive subscription in MyProfile) landed 18:41 — so :8080 serves the pre-#213 binary. Evidence: `grep -c hasLoadedProfileData` on the served `/_framework/ArggonStores.Web.ia8vgpc56z.wasm` = 0 (worktree build = 1). MyOrders worked in the same smoke because its fix (cf5587d1 / 240fd993) dates from Sep 16 and IS in that stale build.

Traced ordering on a hard load (instrumented real-browser run, chromium + playwright against the current build): (1) PublicLayout.OnInitialized subscribes; (2) MyProfile.OnInitialized subscribes synchronously BEFORE any await, OnInitializedAsync sees IsAuthenticated=false and early-returns with the single-load guard unset; (3) the child CustomerAuthGate.OnInitialized subscribes and its OnInitializedAsync is the ONLY starter of CustomerSession.InitializeAsync on this page — restoration cannot complete before the page is subscribed, so a missed notification is structurally impossible; (4) antiforgery → refresh → antiforgery(auth) → /me all 200; (5) IsAuthenticated=true and GuardedOnChange notifies 3 subscribers — in the browser this runs on the network continuation with SynchronizationContext.Current == null, so the page's InvokeAsync(LoadProfileDataAsync) is dispatched rather than inline; (6) the load runs once: prefill set, GET /api/account/addresses 200, StateHasChanged in the finally clears the loader.

Verification: current build passes hard load 3/3 in a real browser (1 instrumented trace + 2 unthrottled + 1 throttled 6x CPU/350ms latency; prefill filled, exactly one address GET, loader cleared). Control: same harness with the pre-#213 MyProfile (no subscription) reproduces the smoke symptom deterministically. New bUnit regression coverage composes the real interleavings the #213 suite approximated with a manual Raise: gate-driven restoration completing off the renderer sync context (thread-pool continuation), and restoration completing during gate bootstrap (pins the subscribe-before-child-init ordering); both assert exactly-once load and self-render. Suite green 1311/1311. ACTION for coordinator: restart/refresh the aspire stack so :8080 serves the post-#213 build, then re-smoke — no code change needed.
Resolucion (coordinator, PR #215): NO hay defecto de codigo - el smoke corrio contra un binario STALE (el wasm servido por :8080 no contenia hasLoadedProfileData; verificado por grep sobre el ensamblado servido vs build actual; control que reproduce el fallo deterministicamente con el MyProfile pre-#213). El MyProfile actual ya sigue la forma funcional de MyOrders (suscripcion sincronica antes de cualquier await; CustomerAuthGate es el unico starter de InitializeAsync en esa pagina, asi que la notificacion nunca puede dispararse antes de la suscripcion). PR #215 agrega la cobertura de regresion de los 2 interleavings que los tests de #213 aproximaban mal (gate-driven con continuacion de network fuera del sync context; restauracion durante bootstrap del gate). Verificacion real-browser del build actual: 4/4 hard loads con exactamente 1 GET de addresses. Lecciones operativas: (1) SIEMPRE rebuild+restart del stack antes de smokes tras merges; (2) los 429 de login/antiforgery degradan al gate de invitado y pueden aparentar 'paginas atascadas'.
