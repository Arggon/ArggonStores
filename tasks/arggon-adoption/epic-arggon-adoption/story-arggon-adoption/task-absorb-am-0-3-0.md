---
type: task
status: in_progress
id: task-absorb-am-0-3-0
title: "absorb ArggonManager 0.3.0 (upgrade skill, priority v4 docs, SKILL refresh)"
assignee: Arggon
branch: feat/absorb-am-0-3-0
parent: story-arggon-adoption
labels: []
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T17:55:01.004Z"
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-absorb-am-0-3-0.md
  Leaves live only under a story. id is the filename stem: task-absorb-am-0-3-0.
  CLI `arggon create task absorb-am-0-3-0` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# absorb ArggonManager 0.3.0 (upgrade skill, priority v4 docs, SKILL refresh)

## Context

Second adopter upgrade, first using the arggon-upgrade skill flow end to end. ArggonManager v0.3.0 brings: section-level upgrade proposals (used for this very absorb), the EOL-normalized provenance fix (re-ack is now safe on our eol=crlf tree), convention v4 `priority` field + `priority migrate` + priority-major `next` ranking (ADR 0009), and a NEW bundled skill (`arggon-upgrade`) delivered by a plain init re-run.

## Acceptance

- [x] `arggon init --full` re-run creates the new bundled skill `.agents/skills/arggon-upgrade/SKILL.md` (created[]), with provenance marker
- [x] Proposals reviewed and merged: SKILL.md refresh (priority migrate command + updated next description), docs/convention.md v4 priority section; informational docs left alone
- [x] `arggon adopt --ack` re-baselines; `arggon validate` ok + `arggon doctor` 0 modified / 0 drifted
- [x] Optional: bump `tasks/.convention.yml` to `version: 4` and declare the priority convention for our tracker
- [x] PR merged to dev referencing this item

## Notes
## Execution notes (2026-09-17)

- Proposal decisions: SKILL.md refreshed wholesale from upstream + marker (8 regions = priority migrate command, v4 prose, region keys); docs/convention.md absorbed both v4 regions (table row + Priority section); SKIPPED as deliberate divergence: .editorconfig (upstream end_of_line=lf conflicts with our eol=crlf), CODEOWNERS (real owners), PULL_REQUEST_TEMPLATE (cosmetic), CONTRIBUTING (regression vs our completed doc); informational docs untouched.
- The new bundled skill `.agents/skills/arggon-upgrade/SKILL.md` was created by the plain init re-run (created[], provenance stamped, acked).
- `tasks/.convention.yml` bumped to `version: 4` — our tracker now officially carries the priority field; envelopes report conventionVersion 4.
- `arggon adopt --ack` re-baselined all 15 managed docs post-absorb (drifted: 0 — the EOL-normalized fix held on our eol=crlf tree).
