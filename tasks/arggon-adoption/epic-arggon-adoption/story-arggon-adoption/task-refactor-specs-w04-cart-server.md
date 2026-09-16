---
type: task
status: in_progress
id: task-refactor-specs-w04-cart-server
title: "Refactor specs w04: cart server"
assignee: Arggon
branch: feat/task-refactor-specs-w04-cart-server
parent: story-arggon-adoption
labels: [documentation]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T18:20:55.179Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-refactor-specs-w04-cart-server
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-refactor-specs-w04-cart-server.md
  Leaves live only under a story. id is the filename stem: task-refactor-specs-w04-cart-server.
  CLI `arggon create task refactor-specs-w04-cart-server` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Refactor specs w04: cart server

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] All 11 family specs refactored to the ADR-0001 contract: migration-provenance `## Design` replaced with behavioral `## Synopsis`; Purposes placeholder-free; error paths verified against `src/` (CartService, OrderService, WebhookEventProcessor, MercadoPagoWebhookController, WebhookEventProcessingService, StockVersionService, StoreInventoryRepository, PosCartState/StorefrontCartState/CartStateBase); vague quantifiers fixed; one-requirement-one-owner cross-refs by spec_id (020/022 client vs 024/095 server split preserved; 071 owns webhook idempotency; 067 owns the paid stock gate; 109 for store scoping).
- [x] Gates: `arggon spec validate` ok 0/0; `arggon spec analyze` no new findings (before → after: no-error-path 60→56, vague-quantifier 12→9, todo-marker 6→6, spec-orphaned 118→118); `arggon validate` ok.
- [x] Docs-only: no changes to `src/` or `tests/`; spec-code gaps reported to coordinator, not absorbed into prose.

## Notes

### 2026-09-16 @Arggon
Family wave of the spec-corpus contract refactor (ADR-0001, `docs/adr/0001-capability-spec-contract.md`). Specs in this wave (11):

- `spec-cart-mutation-serialization`
- `spec-cart-persistence-error-observability`
- `spec-cart-state-unification`
- `spec-cart-upsert-optimistic-concurrency`
- `spec-cart-weight-merge`
- `spec-server-cart-unit-type`
- `spec-order-paid-stock-validation`
- `spec-payment-webhook-inbox`
- `spec-payment-method-tracking`
- `spec-stock-version`
- `spec-stock-cache-freshness`

Per spec: (1) replace the Design migration-provenance boilerplate with a real `## Synopsis` (behavior in one glance, 3-6 normative sentences); (2) Purpose without placeholders — fix any TBD; (3) error/failure scenarios verified against the actual code in `src/` (grep the capability's controllers/services) — document what IS, file gaps as findings back to the coordinator, never invent SHALLs; (4) fix vague quantifiers; (5) keep Given/When/Then acceptance + per-requirement verification checklist consistent with the requirements; (6) one-requirement-one-owner: if this wave's spec restates another spec's normative statement, cross-reference instead. Gates before PR: `arggon spec validate --json` ok 0/0; `arggon spec analyze --json` with no new findings vs baseline (record before/after); `arggon validate` ok. Docs-only: no changes to src/ or tests/. One commit per spec or small groups; conventional commits; stage explicit paths.
