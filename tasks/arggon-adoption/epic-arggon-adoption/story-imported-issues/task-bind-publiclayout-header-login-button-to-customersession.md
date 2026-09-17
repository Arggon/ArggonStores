---
type: task
status: in_progress
id: task-bind-publiclayout-header-login-button-to-customersession
title: Bind PublicLayout header login button to CustomerSession
assignee: Arggon
branch: feat/task-bind-publiclayout-header-login-button-to-customersession
parent: story-imported-issues
labels: [blazor, ux]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T02:00:58.914Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-bind-publiclayout-header-login-button-to-customersession
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-bind-publiclayout-header-login-button-to-customersession.md
  Leaves live only under a story. id is the filename stem: task-bind-publiclayout-header-login-button-to-customersession.
  CLI `arggon create task bind-publiclayout-header-login-button-to-customersession` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Bind PublicLayout header login button to CustomerSession

## Context

El header de PublicLayout mostraba "Iniciar Sesión" hard-codeado también con sesión de cliente activa (detectado en smoke E2E de task-issue-57, PR #127).

## Acceptance

- [x] PublicLayout suscrito a `ICustomerSessionState.OnChange` (baja en `DisposeAsync`, mismo patrón que CustomerAuthGate/bug-issue-59).
- [x] Guest: muestra "Iniciar Sesión" en header desktop, drawer móvil y footer (comportamiento existente preservado).
- [x] Autenticado: muestra identidad del cliente (FullName, fallback a Email), enlace "Mi perfil" (`/account/profile`) y acción "Cerrar sesión" que llama `CustomerSession.SignOut()`; "Iniciar Sesión" oculto en las tres ubicaciones.
- [x] Restauración asíncrona: durante la ventana de restore se muestra el estado guest; cuando `InitializeAsync` completa, `OnChange` invierte el header sin recarga manual (documentado en el código).
- [x] Tests bUnit en `PublicLayoutTest` (12 tests): guest, autenticado, fallback a email, sign-out + OnChange vuelve a guest, restauración tardía, drawer móvil autenticado, footer condicional. Suite Web.Tests: 971/972 green (el único fallo, `DebouncedSearch_RapidKeystrokes_FiresSingleLoadAfterQuietPeriod`, falla igual en dev baseline — preexistente, no relacionado).
- [x] `dotnet build` raíz: 0 errores.

## Notes

### 2026-09-17 @Arggon
Origen: smoke E2E de task-issue-57 (PR #127). El botón 'Iniciar Sesión' del header de PublicLayout está hard-codeado: se muestra también con sesión de cliente activa (verificado con usuario recién registrado viendo su perfil). Debe ligarse a CustomerSession (mostrar cuenta/menu de cliente o 'Mi perfil' cuando IsAuthenticated), consistente con el patrón del storefront. Pendiente de decidir si el POS/manager tienen su propio header (sí: PosLayout/ManagerLayout) — el scope es el layout público.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #148: header ligado a CustomerSession en desktop, drawer móvil Y footer (mismo bug hard-codeado corregido en los tres): invitado → Iniciar Sesión; autenticado → chip de identidad + Mi perfil + Cerrar sesión (SignOut real). Estado durante restauración: guest (documentado), flip vía OnChange sin reload. 12 tests (era 5). 971/972 en corrida completa (1 flake documentado no relacionado).
