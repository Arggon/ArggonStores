---
type: task
status: in_progress
id: task-migrate-order-token-sweep-di
title: "Migrar StorefrontOrderTokenSweepTest a RegisterStorefrontServices (regresión del patrón DI de #405)"
assignee: Arggon
branch: feat/task-migrate-order-token-sweep-di
parent: story-imported-issues
labels: [tests]
created: "2026-09-19"
updated: "2026-09-19"
claimed_at: "2026-09-19T01:55:58.415Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-migrate-order-token-sweep-di
---


<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-migrate-order-token-sweep-di.md
  Leaves live only under a story. id is the filename stem: task-migrate-order-token-sweep-di.
  CLI `arggon create task migrate-order-token-sweep-di` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Migrar StorefrontOrderTokenSweepTest a RegisterStorefrontServices (regresión del patrón DI de #405)

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### Acceptance
- [x] StorefrontOrderTokenSweepTest registra sus servicios exclusivamente vía `RegisterStorefrontServices` (regresión del patrón de #405 eliminada: bloque inline de 8 AddSingleton + JSInterop.Mode + TimeProvider → 1 llamada).
- [x] Suite Web completa 1384/1384; `dotnet format --verify-no-changes` exit 0.

### 2026-09-19 @Arggon
Follow-up del residual de #405 detectado en auditoria: este test (nuevo en el merge de migracion) reintroducia el registro DI inline que task-issue-19 habia centralizado. Migrado a RegisterStorefrontServices (1 llamada reemplaza 8 AddSingleton + JSInterop.Mode + TimeProvider). Suite 1384/1384 + format limpio. Implementado por el coordinator.

### 2026-09-19 @Arggon
Review verdict (coordinator): APPROVED. PR #453 — migracion mecanica al helper (1 llamada reemplaza el bloque inline); suite 1384/1384; format verificado post-commit. Mergeado en dev. Con esto cierra el residual de #405: los tests de Storefront usan todos RegisterStorefrontServices (la duplicacion restante es de tests POS, fuera del alcance original del issue '~10 clases de Storefront').
