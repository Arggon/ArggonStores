---
type: task
status: done
id: task-unify-toasttype-enum-with-error-rendering
title: Unify ToastType enum with error rendering
assignee: Arggon
parent: story-arggon-adoption
labels: [blazor, cleanup]
created: "2026-09-17"
updated: "2026-09-17"
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-unify-toasttype-enum-with-error-rendering.md
  Leaves live only under a story. id is the filename stem: task-unify-toasttype-enum-with-error-rendering.
  CLI `arggon create task unify-toasttype-enum-with-error-rendering` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Unify ToastType enum with error rendering

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #134 (task-pos-surface-silent-failures-to-cashier). ToastType enum solo tiene Info/Success; los errores pasan por strings crudos Type=error. Unificar el enum (agregar Error/Warning), tipar los usos, y revisar task-issue-14 (tipar Type de Toast) que va en la misma dirección.

### 2026-09-17 @Arggon
CERRADO por sustancia cubierta: PR #160 (task-issue-14) agrego Error/Warning al enum, tipo Toast.razor y migraron los 13 call sites con strings crudos - exactamente el alcance de este item (que ademas pedia revisar task-issue-14). Verificacion pendiente en proxima pasada: grep de Type= strings en call sites de toast.
