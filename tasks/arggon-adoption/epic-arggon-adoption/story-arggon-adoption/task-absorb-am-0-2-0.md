---
type: task
status: in_progress
id: task-absorb-am-0-2-0
title: absorb ArggonManager 0.2.0 updates (templates + methodology + skill)
assignee: Arggon
branch: feat/absorb-am-0-2-0
parent: story-arggon-adoption
labels: []
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T13:34:07.064Z"
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-absorb-am-0-2-0.md
  Leaves live only under a story. id is the filename stem: task-absorb-am-0-2-0.
  CLI `arggon create task absorb-am-0-2-0` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# absorb ArggonManager 0.2.0 updates (templates + methodology + skill)

## Context

ArggonManager shipped v0.2.0 with adopter-facing changes: the new spec pipeline commands (`spec import openspec`, `spec analyze --baseline/--save-baseline`, `spec audit`), a **non-functional review bar (quality/scalability/security) + blocking smoke gate** in the methodology (ADR 0008 upstream), the phased spec-corpus adoption checklist, and an updated agent skill. Doctor reports 9 of our 14 managed docs as `outdated` (upstream templates moved since the 2026-09-15 adoption).

Update mechanism (new in ArggonManager 0.2.0): `arggon init --full --propose` writes section-level side-file proposals (`<dest>.proposed-0.2.0`) — only the template regions that changed since each doc was generated, with anchors; originals byte-untouched. We review each proposal, merge what applies, keep deliberate divergence, then re-ack with `arggon adopt --ack`.

## Acceptance

- [ ] `arggon init --full --propose` run; every proposal reviewed against its original (apply template gains at the anchors; keep our curated/project-specific content; delete each side file after handling)
- [ ] SKILL.md, docs/engineering.md and docs/convention.md carry the 0.2.0 methodology (new commands, non-functional review bar, blocking smoke gate) — the highest-value regions
- [ ] Deliberate divergence kept where our content is project-specific (documented per-doc in the PR body)
- [ ] `arggon adopt --ack` re-baselines the merged docs; proposal side files removed
- [ ] `arggon validate` ok + `arggon doctor` 0 modified / 0 drifted; `outdated` reduced to deliberately-diverged docs only
- [ ] PR merged referencing this item

## Notes
