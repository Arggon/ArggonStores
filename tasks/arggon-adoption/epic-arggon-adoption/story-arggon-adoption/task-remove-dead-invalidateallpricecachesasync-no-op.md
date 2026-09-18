---
type: task
status: todo
id: task-remove-dead-invalidateallpricecachesasync-no-op
title: Remove dead InvalidateAllPriceCachesAsync no-op
parent: story-arggon-adoption
labels: [api, cleanup]
created: "2026-09-17"
updated: "2026-09-17"
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-remove-dead-invalidateallpricecachesasync-no-op.md
  Leaves live only under a story. id is the filename stem: task-remove-dead-invalidateallpricecachesasync-no-op.
  CLI `arggon create task remove-dead-invalidateallpricecachesasync-no-op` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Remove dead InvalidateAllPriceCachesAsync no-op

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #206 (task-cache-write-paths). InvalidateAllPriceCachesAsync es un no-op muerto que permanece en IStoreProductPriceResolver/StoreProductPriceResolver. Eliminar de interface e implementacion + barrer callers (si existen).
