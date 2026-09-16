---
type: task
status: in_progress
id: task-refactor-specs-w11-tests-quality
title: "Refactor specs w11: tests quality"
assignee: Arggon
branch: feat/task-refactor-specs-w11-tests-quality
parent: story-arggon-adoption
labels: [documentation]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T19:15:58.285Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-refactor-specs-w11-tests-quality
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-refactor-specs-w11-tests-quality.md
  Leaves live only under a story. id is the filename stem: task-refactor-specs-w11-tests-quality.
  CLI `arggon create task refactor-specs-w11-tests-quality` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Refactor specs w11: tests quality

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] All 9 family specs refactored to the ADR-0001 contract (Purpose without placeholders, real Synopsis, verified failure paths, no new analyze findings; `arggon spec validate` 0/0; `arggon validate` ok; `arggon spec analyze` no-error-path 26→23, zero new findings).

## Notes

### 2026-09-16 @Arggon
Family wave of the spec-corpus contract refactor (ADR-0001, `docs/adr/0001-capability-spec-contract.md`). Specs in this wave (9):

- `spec-application-dependency-isolation`
- `spec-application-service-unit-tests`
- `spec-async-cancellation`
- `spec-bunit-component-tests`
- `spec-coverage-gating`
- `spec-e2e-testing`
- `spec-postgresql-testcontainers`
- `spec-service-unit-tests`
- `spec-test-suite-determinism`

Per spec: (1) replace the Design migration-provenance boilerplate with a real `## Synopsis` (behavior in one glance, 3-6 normative sentences); (2) Purpose without placeholders — fix any TBD; (3) error/failure scenarios verified against the actual code in `src/` (grep the capability's controllers/services) — document what IS, file gaps as findings back to the coordinator, never invent SHALLs; (4) fix vague quantifiers; (5) keep Given/When/Then acceptance + per-requirement verification checklist consistent with the requirements; (6) one-requirement-one-owner: if this wave's spec restates another spec's normative statement, cross-reference instead. Gates before PR: `arggon spec validate --json` ok 0/0; `arggon spec analyze --json` with no new findings vs baseline (record before/after); `arggon validate` ok. Docs-only: no changes to src/ or tests/. One commit per spec or small groups; conventional commits; stage explicit paths.
