---
type: task
status: todo
id: task-bind-publiclayout-header-login-button-to-customersession
title: Bind PublicLayout header login button to CustomerSession
parent: story-imported-issues
labels: [blazor, ux]
created: "2026-09-17"
updated: "2026-09-17"
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-bind-publiclayout-header-login-button-to-customersession.md
  Leaves live only under a story. id is the filename stem: task-bind-publiclayout-header-login-button-to-customersession.
  CLI `arggon create task bind-publiclayout-header-login-button-to-customersession` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Bind PublicLayout header login button to CustomerSession

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: smoke E2E de task-issue-57 (PR #127). El botón 'Iniciar Sesión' del header de PublicLayout está hard-codeado: se muestra también con sesión de cliente activa (verificado con usuario recién registrado viendo su perfil). Debe ligarse a CustomerSession (mostrar cuenta/menu de cliente o 'Mi perfil' cuando IsAuthenticated), consistente con el patrón del storefront. Pendiente de decidir si el POS/manager tienen su propio header (sí: PosLayout/ManagerLayout) — el scope es el layout público.
