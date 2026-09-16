---
type: task
status: in_progress
id: task-refactor-specs-w03-api-data-contracts
title: "Refactor specs w03: api data contracts"
assignee: Arggon
branch: feat/task-refactor-specs-w03-api-data-contracts
parent: story-arggon-adoption
labels: [documentation]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T18:20:52.967Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-refactor-specs-w03-api-data-contracts
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-refactor-specs-w03-api-data-contracts.md
  Leaves live only under a story. id is the filename stem: task-refactor-specs-w03-api-data-contracts.
  CLI `arggon create task refactor-specs-w03-api-data-contracts` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Refactor specs w03: api data contracts

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] All 16 w03 api-data-contract specs refactored to the ADR-0001 contract (Purpose, Synopsis, verified error paths, concrete quantifiers, spec_id cross-references); `arggon spec validate` 0/0, `arggon spec analyze` with no new findings vs baseline, `arggon validate` ok.

## Notes

### 2026-09-16 @Arggon
Family wave of the spec-corpus contract refactor (ADR-0001, `docs/adr/0001-capability-spec-contract.md`). Specs in this wave (16):

- `spec-public-endpoint-caching`
- `spec-server-side-pagination`
- `spec-product-search`
- `spec-receipt-count-query`
- `spec-rate-limiting`
- `spec-store-isolation`
- `spec-store-mercadopago-credentials`
- `spec-store-settings`
- `spec-store-price-only`
- `spec-storefront-unknown-store-contract`
- `spec-storefront-test-fixtures`
- `spec-centralized-app-routes`
- `spec-money-formatting`
- `spec-stock-quantity-formatting`
- `spec-order-status-localization`
- `spec-catalog-caching`

Per spec: (1) replace the Design migration-provenance boilerplate with a real `## Synopsis` (behavior in one glance, 3-6 normative sentences); (2) Purpose without placeholders — fix any TBD; (3) error/failure scenarios verified against the actual code in `src/` (grep the capability's controllers/services) — document what IS, file gaps as findings back to the coordinator, never invent SHALLs; (4) fix vague quantifiers; (5) keep Given/When/Then acceptance + per-requirement verification checklist consistent with the requirements; (6) one-requirement-one-owner: if this wave's spec restates another spec's normative statement, cross-reference instead. Gates before PR: `arggon spec validate --json` ok 0/0; `arggon spec analyze --json` with no new findings vs baseline (record before/after); `arggon validate` ok. Docs-only: no changes to src/ or tests/. One commit per spec or small groups; conventional commits; stage explicit paths.
