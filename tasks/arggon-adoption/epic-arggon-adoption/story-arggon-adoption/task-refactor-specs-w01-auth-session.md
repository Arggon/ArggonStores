---
type: task
status: in_progress
id: task-refactor-specs-w01-auth-session
title: "Refactor specs w01: auth session"
assignee: Arggon
branch: feat/task-refactor-specs-w01-auth-session
parent: story-arggon-adoption
labels: [documentation]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T18:05:04.848Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-refactor-specs-w01-auth-session
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-refactor-specs-w01-auth-session.md
  Leaves live only under a story. id is the filename stem: task-refactor-specs-w01-auth-session.
  CLI `arggon create task refactor-specs-w01-auth-session` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Refactor specs w01: auth session

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] All 11 family specs rewritten to ADR-0001 contract (Purpose / Synopsis / verified error paths), `arggon spec validate` 0/0, `arggon spec analyze` no new findings vs baseline, `arggon validate` ok; PR opened (docs-only wave; spec-code divergences reported to coordinator, not fixed).

## Notes

### 2026-09-16 @Arggon
Family wave of the spec-corpus contract refactor (ADR-0001, `docs/adr/0001-capability-spec-contract.md`). Specs in this wave (11):

- `spec-api-client-error-handling`
- `spec-conditional-login-button`
- `spec-customer-session`
- `spec-customer-accounts`
- `spec-login-error-display`
- `spec-marketplace-gating`
- `spec-rate-limit-ui-feedback`
- `spec-refresh-tokens`
- `spec-session-persistence`
- `spec-token-manager`
- `spec-ui-login-password-visibility`

Per spec: (1) replace the Design migration-provenance boilerplate with a real `## Synopsis` (behavior in one glance, 3-6 normative sentences); (2) Purpose without placeholders — fix any TBD; (3) error/failure scenarios verified against the actual code in `src/` (grep the capability's controllers/services) — document what IS, file gaps as findings back to the coordinator, never invent SHALLs; (4) fix vague quantifiers; (5) keep Given/When/Then acceptance + per-requirement verification checklist consistent with the requirements; (6) one-requirement-one-owner: if this wave's spec restates another spec's normative statement, cross-reference instead. Gates before PR: `arggon spec validate --json` ok 0/0; `arggon spec analyze --json` with no new findings vs baseline (record before/after); `arggon validate` ok. Docs-only: no changes to src/ or tests/. One commit per spec or small groups; conventional commits; stage explicit paths.
