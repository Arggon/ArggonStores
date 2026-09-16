---
type: task
status: in_progress
id: task-refactor-specs-w08-pos-shifts-cash
title: "Refactor specs w08: pos shifts cash"
assignee: Arggon
branch: feat/task-refactor-specs-w08-pos-shifts-cash
parent: story-arggon-adoption
labels: [documentation]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T18:52:43.670Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-refactor-specs-w08-pos-shifts-cash
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-refactor-specs-w08-pos-shifts-cash.md
  Leaves live only under a story. id is the filename stem: task-refactor-specs-w08-pos-shifts-cash.
  CLI `arggon create task refactor-specs-w08-pos-shifts-cash` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Refactor specs w08: pos shifts cash

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] All 10 w08 pos-shifts-cash specs refactored to ADR-0001 contract (Purpose without placeholders, Synopsis replacing Design boilerplate, verified error paths, gates green).

## Notes

### 2026-09-16 @Arggon
Family wave of the spec-corpus contract refactor (ADR-0001, `docs/adr/0001-capability-spec-contract.md`). Specs in this wave (10):

- `spec-pos-shift-modals`
- `spec-pos-stock-atomic-deduction`
- `spec-pos-stock-validation`
- `spec-shift-header-badge`
- `spec-shift-onboarding`
- `spec-cash-management`
- `spec-cash-screens-mobile`
- `spec-restock-deep-link`
- `spec-swa-pos-publish`
- `spec-orders-signalr-server-push`

Per spec: (1) replace the Design migration-provenance boilerplate with a real `## Synopsis` (behavior in one glance, 3-6 normative sentences); (2) Purpose without placeholders — fix any TBD; (3) error/failure scenarios verified against the actual code in `src/` (grep the capability's controllers/services) — document what IS, file gaps as findings back to the coordinator, never invent SHALLs; (4) fix vague quantifiers; (5) keep Given/When/Then acceptance + per-requirement verification checklist consistent with the requirements; (6) one-requirement-one-owner: if this wave's spec restates another spec's normative statement, cross-reference instead. Gates before PR: `arggon spec validate --json` ok 0/0; `arggon spec analyze --json` with no new findings vs baseline (record before/after); `arggon validate` ok. Docs-only: no changes to src/ or tests/. One commit per spec or small groups; conventional commits; stage explicit paths.
