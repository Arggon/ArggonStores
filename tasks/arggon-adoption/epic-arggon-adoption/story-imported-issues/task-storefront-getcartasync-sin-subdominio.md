---
type: task
status: in_progress
id: task-storefront-getcartasync-sin-subdominio
title: "Storefront: GetCartAsync sin subdominio"
assignee: Arggon
branch: feat/task-storefront-getcartasync-sin-subdominio
parent: story-imported-issues
labels: []
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T00:48:24.299Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-storefront-getcartasync-sin-subdominio
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-storefront-getcartasync-sin-subdominio.md
  Leaves live only under a story. id is the filename stem: task-storefront-getcartasync-sin-subdominio.
  CLI `arggon create task storefront-getcartasync-sin-subdominio` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Storefront: GetCartAsync sin subdominio

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-16 @Arggon
Origen: code review de bug-issue-27 (PR #85). `StorefrontService.GetCartAsync` (usado por la resolución de conflictos vía `TryReadServerCartAsync`) tampoco envía `?subdomain=`, mientras el controller `GetCartById` declara `[FromQuery] string subdomain`. Funciona hoy porque el lookup por cart-id tolera el fallo, pero es inconsistente con el contrato del resto de las llamadas storefront (ver spec-storefront-unknown-store-contract-126). Unificar el patrón y agregar cobertura bUnit.
