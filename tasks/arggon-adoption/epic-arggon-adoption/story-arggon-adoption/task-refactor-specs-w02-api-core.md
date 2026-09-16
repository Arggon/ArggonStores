---
type: task
status: in_progress
id: task-refactor-specs-w02-api-core
title: "Refactor specs w02: api core"
assignee: Arggon
branch: feat/task-refactor-specs-w02-api-core
parent: story-arggon-adoption
labels: [documentation]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T18:05:07.056Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-refactor-specs-w02-api-core
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-refactor-specs-w02-api-core.md
  Leaves live only under a story. id is the filename stem: task-refactor-specs-w02-api-core.
  CLI `arggon create task refactor-specs-w02-api-core` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Refactor specs w02: api core

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] All 11 family specs rewritten to ADR-0001 (Purpose / Synopsis / verified error paths / checklists); `arggon spec validate` 0/0; `arggon spec analyze` no new findings (207 → 204, 3 `no-error-path` resolved); `arggon validate` ok. Gaps found reported in the PR body (WebhookEventProcessor message-text classification, Blazor WASM has no OTel, explicit OTel service names unset, health-endpoint/check mapping drifted from spec).

## Notes

### 2026-09-16 @Arggon
Family wave of the spec-corpus contract refactor (ADR-0001, `docs/adr/0001-capability-spec-contract.md`). Specs in this wave (11):

- `spec-api-exception`
- `spec-api-health-checks`
- `spec-api-money-formatting`
- `spec-controller-error-handling`
- `spec-result-error-handling`
- `spec-configuration`
- `spec-connection-pool-config`
- `spec-cors-config`
- `spec-db-migration-control`
- `spec-dependency-security`
- `spec-observability`

Per spec: (1) replace the Design migration-provenance boilerplate with a real `## Synopsis` (behavior in one glance, 3-6 normative sentences); (2) Purpose without placeholders — fix any TBD; (3) error/failure scenarios verified against the actual code in `src/` (grep the capability's controllers/services) — document what IS, file gaps as findings back to the coordinator, never invent SHALLs; (4) fix vague quantifiers; (5) keep Given/When/Then acceptance + per-requirement verification checklist consistent with the requirements; (6) one-requirement-one-owner: if this wave's spec restates another spec's normative statement, cross-reference instead. Gates before PR: `arggon spec validate --json` ok 0/0; `arggon spec analyze --json` with no new findings vs baseline (record before/after); `arggon validate` ok. Docs-only: no changes to src/ or tests/. One commit per spec or small groups; conventional commits; stage explicit paths.
