---
type: task
status: in_progress
id: task-evaluate-per-load-cts-for-storedetail-param-changes
title: Evaluate per-load CTS for StoreDetail param changes
assignee: Arggon
branch: feat/task-evaluate-per-load-cts-for-storedetail-param-changes
parent: story-imported-issues
labels: [blazor, reliability]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T12:50:26.655Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-evaluate-per-load-cts-for-storedetail-param-changes
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-evaluate-per-load-cts-for-storedetail-param-changes.md
  Leaves live only under a story. id is the filename stem: task-evaluate-per-load-cts-for-storedetail-param-changes.
  CLI `arggon create task evaluate-per-load-cts-for-storedetail-param-changes` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Evaluate per-load CTS for StoreDetail param changes

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #128 (bug-issue-55). El fetch de StoreDetail vive en OnParametersSetAsync: puede re-correr en navegaciones SPA con subdominio nuevo. El token ligado a disposal cubre la carrera de dispose, pero no la re-entrancia por cambio de parámetros (respuesta vieja puede resolver después de la nueva). Evaluar CTS por-load linkeado al disposal (como productsCts de Storefront) si ese escenario es real; descartar con justificación si no.
