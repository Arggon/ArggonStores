---
type: task
status: in_progress
id: task-consolidate-duplicated-specs-per-audit
title: Consolidate duplicated specs per audit
assignee: Arggon
branch: feat/task-consolidate-duplicated-specs-per-audit
parent: story-arggon-adoption
labels: [priority-high, documentation]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T17:51:51.221Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-consolidate-duplicated-specs-per-audit
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-consolidate-duplicated-specs-per-audit.md
  Leaves live only under a story. id is the filename stem: task-consolidate-duplicated-specs-per-audit.
  CLI `arggon create task consolidate-duplicated-specs-per-audit` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Consolidate duplicated specs per audit

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-16 @Arggon
Consolidations ordered by confidence (evidence in task-specs-audit-duplicates-and-merge-candidates):

## Checklist

- [x] 1. `session-persistence-100` absorbs `api-client-error-handling-001`'s "401 triggers silent refresh + retry" requirement (already diverging: AuthState.Logout() vs token-manager routing); 001 keeps only the ApiException contract.
- [x] 2. `cart-upsert-optimistic-concurrency-024` absorbs `cart-upsert-atomicity-023` (atomicity restated; fold in create-path + item-count requirements).
- [x] 3. `rate-limiting-087` absorbs `storefront-order-rate-limiting-122` (order-creation policy defined only in 122; both payment-preference routes coexist).
- [x] 4. `shared-dto-package-101` absorbs `api-dto-consolidation-002` + `blazor-dto-migration-014` (three deltas of one migration → three requirement groups).
- [x] 5. Split `ui-component-upgrades-133`: motion requirements → `ui-design-foundation-134`; component token fixes (DonutChart/Receipt/PendingOrdersSidebar) → `ui-page-redesign-137`.
- [x] 6. Extract shared `mobile-card-list-pattern` spec from the verbatim styling requirements repeated in 027/045/046/093; fold `dashboard-recent-movements-mobile-045` + `dashboard-stock-alerts-mobile-046` into one dashboard-mobile spec; reword `storefront-catalog-pagination-119`'s "Single page hides controls" as a cross-reference to `shared-pager-navigation-102`.

Minors: rename `service-unit-tests-099` → blazor-service-unit-tests (name collision with 007); rename 043's "Customer updates profile" scenario (title collision with 041). After each merge: update AGENTS.md/ARCHITECTURE.md spec citations if they reference an absorbed id, re-run `arggon spec validate` + `spec analyze`. Every merge is content-reconciling, never lossy: normative scenarios move, they are not deleted. Target corpus: ~130-131 files.
