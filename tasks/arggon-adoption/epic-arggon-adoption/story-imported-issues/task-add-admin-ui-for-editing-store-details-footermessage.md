---
type: task
status: in_progress
id: task-add-admin-ui-for-editing-store-details-footermessage
title: Add admin UI for editing store details (FooterMessage)
assignee: Arggon
branch: feat/task-add-admin-ui-for-editing-store-details-footermessage
parent: story-imported-issues
labels: [blazor, ux]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T02:53:34.800Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-add-admin-ui-for-editing-store-details-footermessage
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-add-admin-ui-for-editing-store-details-footermessage.md
  Leaves live only under a story. id is the filename stem: task-add-admin-ui-for-editing-store-details-footermessage.
  CLI `arggon create task add-admin-ui-for-editing-store-details-footermessage` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Add admin UI for editing store details (FooterMessage)

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #144 (task-wire-footermessage-update-path). FooterMessage ya es configurable vía API pero INALCANZABLE desde la UI: no existe formulario admin de edición del Store (CreateStore.razor solo crea; StoreSettings.razor edita StoreSettings, no la entidad). Agregar edición de detalles del store (nombre/dirección/footer message) en el admin, con label-wrapper visible y validaciones del dominio (500 chars footer).
