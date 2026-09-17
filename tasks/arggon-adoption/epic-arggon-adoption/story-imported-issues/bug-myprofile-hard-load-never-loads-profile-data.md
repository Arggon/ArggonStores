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

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: smoke E2E delegado post-merge de PR #213 (task-apply-reactive-session-restoration-pattern-to-myprofile). FAIL repro 3/3: hard load en /account/profile con sesion valida - la restauracion completa (antiforgery -> refresh -> /me, todo 200) y el contenido autenticado renderiza (header con nombre/email), pero Nombre completo vacio, Direcciones atascado en 'Cargando direcciones...' 30+s y CERO requests de datos (GET addresses = 0). Sin errores de consola. SPA navigate away-and-back recupera perfectamente (1 GET, prefill ok) - la guardia single-load funciona; el trigger reactivo (OnChange -> LoadProfileDataAsync) nunca produce el fetch en el browser real. Diferencia sospechada vs MyOrders (que SI funciona en hard load): orden de inicializacion - si MyProfile subscribe OnChange DESPUES de await de restauracion (o el OnChange ya disparo antes de la suscripcion), la notificacion se pierde; MyOrders subscribe primero y chequea despues. Los tests bUnit de #213 no lo reproducen (interleaving del dispatcher real distinto). Evidencia: /tmp/smoke-r2-*.png, logs myprofile-hardload*.log. Patron de fix: suscribir sincronicamente en OnInitialized ANTES de cualquier await, luego chequear estado actual (o esperar el readiness de la sesion).
