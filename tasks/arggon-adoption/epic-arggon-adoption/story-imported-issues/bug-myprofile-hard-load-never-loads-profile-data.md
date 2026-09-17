---
type: bug
status: todo
id: bug-myprofile-hard-load-never-loads-profile-data
title: MyProfile hard load never loads profile data
parent: story-imported-issues
labels: [blazor, bug]
created: "2026-09-17"
updated: "2026-09-17"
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

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: smoke E2E delegado post-merge de PR #213 (task-apply-reactive-session-restoration-pattern-to-myprofile). FAIL repro 3/3: hard load en /account/profile con sesion valida - la restauracion completa (antiforgery -> refresh -> /me, todo 200) y el contenido autenticado renderiza (header con nombre/email), pero Nombre completo vacio, Direcciones atascado en 'Cargando direcciones...' 30+s y CERO requests de datos (GET addresses = 0). Sin errores de consola. SPA navigate away-and-back recupera perfectamente (1 GET, prefill ok) - la guardia single-load funciona; el trigger reactivo (OnChange -> LoadProfileDataAsync) nunca produce el fetch en el browser real. Diferencia sospechada vs MyOrders (que SI funciona en hard load): orden de inicializacion - si MyProfile subscribe OnChange DESPUES de await de restauracion (o el OnChange ya disparo antes de la suscripcion), la notificacion se pierde; MyOrders subscribe primero y chequea despues. Los tests bUnit de #213 no lo reproducen (interleaving del dispatcher real distinto). Evidencia: /tmp/smoke-r2-*.png, logs myprofile-hardload*.log. Patron de fix: suscribir sincronicamente en OnInitialized ANTES de cualquier await, luego chequear estado actual (o esperar el readiness de la sesion).

### 2026-09-17 @Arggon
Resolucion (coordinator, PR #215): NO hay defecto de codigo - el smoke corrio contra un binario STALE (el wasm servido por :8080 no contenia hasLoadedProfileData; verificado por grep sobre el ensamblado servido vs build actual; control que reproduce el fallo deterministicamente con el MyProfile pre-#213). El MyProfile actual ya sigue la forma funcional de MyOrders (suscripcion sincronica antes de cualquier await; CustomerAuthGate es el unico starter de InitializeAsync en esa pagina, asi que la notificacion nunca puede dispararse antes de la suscripcion). PR #215 agrega la cobertura de regresion de los 2 interleavings que los tests de #213 aproximaban mal (gate-driven con continuacion de network fuera del sync context; restauracion durante bootstrap del gate). Verificacion real-browser del build actual: 4/4 hard loads con exactamente 1 GET de addresses. Lecciones operativas: (1) SIEMPRE rebuild+restart del stack antes de smokes tras merges; (2) los 429 de login/antiforgery degradan al gate de invitado y pueden aparentar 'paginas atascadas'.
