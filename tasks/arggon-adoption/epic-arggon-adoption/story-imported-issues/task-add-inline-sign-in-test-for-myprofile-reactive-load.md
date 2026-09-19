---
type: task
status: in_progress
id: task-add-inline-sign-in-test-for-myprofile-reactive-load
title: Add inline sign-in test for MyProfile reactive load
assignee: Arggon
branch: feat/task-add-inline-sign-in-test-for-myprofile-reactive-load
parent: story-imported-issues
labels: [tests]
created: "2026-09-17"
updated: "2026-09-19"
claimed_at: "2026-09-19T16:25:18.158Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-add-inline-sign-in-test-for-myprofile-reactive-load
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-add-inline-sign-in-test-for-myprofile-reactive-load.md
  Leaves live only under a story. id is the filename stem: task-add-inline-sign-in-test-for-myprofile-reactive-load.
  CLI `arggon create task add-inline-sign-in-test-for-myprofile-reactive-load` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Add inline sign-in test for MyProfile reactive load

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] `Profile_InlineSignIn_AfterPageInitialized_LoadsProfileDataExactlyOnce` en `tests/ArggonStores.Web.Tests/Pages/AccountPagesTest.cs`: página montada como guest (cero fetches), sign-in inline (mock replica el `ApplySignIn` real: adopta sesión + levanta `OnChange`) → prefill (nombre/teléfono) y fila de dirección renderizadas, `GetAddressesAsync` `Times.Once`, y sigue `Times.Once` tras un `OnChange` posterior (guard `hasLoadedProfileData`). Filtro `AccountPagesTest` 28/28 y suite `ArggonStores.Web.Tests` completa verdes.

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #213 (task-apply-reactive-session-restoration-pattern-to-myprofile). El fix arregla ademas el camino de sign-in INLINE (perfil ya inicializado + sesion establecida por el gate: prefill/direcciones nunca cargaban antes). Los 4 tests nuevos cubren late-restoration y SPA; agregar el caso especifico inline sign-in -> carga unica de datos.

### 2026-09-19 @Arggon
Agregado Profile_InlineSignIn_AfterPageInitialized_LoadsProfileDataExactlyOnce en tests/ArggonStores.Web.Tests/Pages/AccountPagesTest.cs: pagina montada como guest (cero fetches), sign-in inline donde el mock replica el ApplySignIn real (adopta sesion + levanta OnChange) → prefill nombre/telefono y fila de direccion renderizadas, GetAddressesAsync Times.Once, y sigue Times.Once tras un OnChange posterior (guard hasLoadedProfileData → carga unica). Filtro AccountPagesTest 28/28, suite Web.Tests completa 1385/1385. PR a continuacion.

### 2026-09-19 @Arggon
Review verdict (coordinator): APPROVED. PR #471 — el test pina el camino inline real (LoginAsync que replica ApplySignIn con OnChange — hallazgo correcto: el test inline preexistente solo flibeaba IsAuthenticated y por eso nunca cubria la carga de datos); guest=0 fetches, sign-in→prefill+direcciones, Times.Once sostenido tras OnChange posterior (guard hasLoadedProfileData). Filtro 28/28 + suite 1385/1385. Mergeado en dev.
