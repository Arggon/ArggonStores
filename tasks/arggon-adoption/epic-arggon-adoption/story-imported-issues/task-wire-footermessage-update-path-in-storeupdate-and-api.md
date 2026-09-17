---
type: task
status: todo
id: task-wire-footermessage-update-path-in-storeupdate-and-api
title: Wire FooterMessage update path in Store.Update and API
parent: story-imported-issues
labels: [api, blazor]
created: "2026-09-17"
updated: "2026-09-17"
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-wire-footermessage-update-path-in-storeupdate-and-api.md
  Leaves live only under a story. id is the filename stem: task-wire-footermessage-update-path-in-storeupdate-and-api.
  CLI `arggon create task wire-footermessage-update-path-in-storeupdate-and-api` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Wire FooterMessage update path in Store.Update and API

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #135 (task-issue-71). Store.Update(...) y UpdateStoreDto no manejan FooterMessage: UpdateAsync acepta request.FooterMessage pero lo ignora silenciosamente, y no existe camino de dominio para setearlo post-construcción (solo writes directos/seed). Es decir: el footer message no es configurable vía API hoy. Wire: incluir en Update, propagar en DTO/service, test.
