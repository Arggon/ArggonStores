---
type: task
status: in_progress
id: task-implement-scroll-into-view-for-checkout-form-reveal-042
title: Implement scroll-into-view for checkout form reveal (042)
assignee: Arggon
branch: feat/task-implement-scroll-into-view-for-checkout-form-reveal-042
parent: story-arggon-adoption
labels: [ux]
created: "2026-09-16"
updated: "2026-09-19"
claimed_at: "2026-09-19T16:33:30.831Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-implement-scroll-into-view-for-checkout-form-reveal-042
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-implement-scroll-into-view-for-checkout-form-reveal-042.md
  Leaves live only under a story. id is the filename stem: task-implement-scroll-into-view-for-checkout-form-reveal-042.
  CLI `arggon create task implement-scroll-into-view-for-checkout-form-reveal-042` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Implement scroll-into-view for checkout form reveal (042)

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-16 @Arggon
Origen: ola W05 (task-refactor-specs-w05-cart-storefront-ux, PR #93). `spec-customer-checkout-042` exige que el formulario revelado haga scroll-into-view con smooth behavior respetando `prefers-reduced-motion` y sin quedar oculto por elementos sticky; el código solo hace `FocusAsync` del campo nombre (`StorefrontCheckout.OnAfterRenderAsync`). El SHALL queda en la spec con nota de implementation-status; implementar el orchestration o degradar la spec con decisión de producto.
