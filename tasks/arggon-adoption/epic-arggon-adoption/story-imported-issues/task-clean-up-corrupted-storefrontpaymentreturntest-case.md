---
type: task
status: in_progress
id: task-clean-up-corrupted-storefrontpaymentreturntest-case
title: Clean up corrupted StorefrontPaymentReturnTest case
assignee: Arggon
branch: feat/task-clean-up-corrupted-storefrontpaymentreturntest-case
parent: story-imported-issues
labels: [tests, cleanup]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T12:49:57.182Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-clean-up-corrupted-storefrontpaymentreturntest-case
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-clean-up-corrupted-storefrontpaymentreturntest-case.md
  Leaves live only under a story. id is the filename stem: task-clean-up-corrupted-storefrontpaymentreturntest-case.
  CLI `arggon create task clean-up-corrupted-storefrontpaymentreturntest-case` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Clean up corrupted StorefrontPaymentReturnTest case

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #162 (task-sweep-stale-guest-order-tokens). StorefrontPaymentReturnTest ~lineas 124-141: test con nombre/URL corruptos (foo_orderId, literal suelto en SimilarlyNamedQueryParams_DoNotTriggerPaymentReturnState) - probable artefacto de edicion de PR #123. Verificar que escenario cubria y reescribirlo limpio (o eliminarlo si esta cubierto por otro test).
