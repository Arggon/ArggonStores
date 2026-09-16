---
type: task
status: in_progress
id: task-define-capability-spec-contract-adr-0001
title: Define capability-spec contract (ADR-0001)
assignee: Arggon
branch: feat/task-define-capability-spec-contract-adr-0001
parent: story-arggon-adoption
labels: [architecture]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T17:52:54.833Z"
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-define-capability-spec-contract-adr-0001.md
  Leaves live only under a story. id is the filename stem: task-define-capability-spec-contract-adr-0001.
  CLI `arggon create task define-capability-spec-contract-adr-0001` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Define capability-spec contract (ADR-0001)

## Context

The spec corpus refactor (consolidation + contract rewrite waves) needs a ratified definition of "compliant with the ArggonManager spec contract" before any wave edits specs. This task ratifies it as ADR-0001 and encodes the enforceable rules in `docs/engineering.md`.

## Acceptance

- [x] ADR-0001 drafted: template (Purpose / Synopsis / Acceptance criteria + verification checklist), one-requirement-one-owner rule, code-verified error-path rule, consolidation-before-rewrite ordering, gates (spec validate clean; analyze with zero non-orphan findings; orphan warns accepted, never gamed).
- [x] `docs/engineering.md` writing standards updated to reference and enforce the contract.
- [x] Alternatives considered and rejected with rationale (delta model, layer-level mega-specs, code-generated specs).

## Notes
