---
type: task
status: in_progress
id: task-fix-unitproductmodal-onfocus-csp-blocked-handler
title: Fix UnitProductModal onfocus CSP-blocked handler
assignee: Arggon
branch: feat/task-fix-unitproductmodal-onfocus-csp-blocked-handler
parent: story-arggon-adoption
labels: [blazor]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T07:47:03.119Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-fix-unitproductmodal-onfocus-csp-blocked-handler
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-fix-unitproductmodal-onfocus-csp-blocked-handler.md
  Leaves live only under a story. id is the filename stem: task-fix-unitproductmodal-onfocus-csp-blocked-handler.
  CLI `arggon create task fix-unitproductmodal-onfocus-csp-blocked-handler` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Fix UnitProductModal onfocus CSP-blocked handler

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: sweep de PR #157 (task-remove-dead-onfocus). UnitProductModal.razor:28 conserva onfocus= this.select() literal - vivo en dev, bloqueado por CSP en produccion (mismo hallazgo que los modals de inventario). Mismo fix: InputSelectInterop + inputSelect.js, o remover si el select-on-focus no aporta ahi.
