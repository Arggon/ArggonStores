---
type: task
status: in_progress
id: task-specs-audit-duplicates-and-merge-candidates
title: "Specs audit: duplicates and merge candidates"
assignee: Arggon
parent: story-arggon-adoption
labels: [priority-high]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T17:26:08.643Z"
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-specs-audit-duplicates-and-merge-candidates.md
  Leaves live only under a story. id is the filename stem: task-specs-audit-duplicates-and-merge-candidates.
  CLI `arggon create task specs-audit-duplicates-and-merge-candidates` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Specs audit: duplicates and merge candidates

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-16 @Arggon
**Scope (designated NEXT work item, priority-high per backlog decision 2026-09-16):** docs/specs/ holds 138 migrated capability specs; this task delivers an exhaustive duplicate/merge validation: (1) programmatic similarity pass over all 138 (shingle/Jaccard + title/slug similarity + exact shared requirement lines), (2) manual review of every candidate pair against capability boundaries (api-* vs blazor-* layers, per-surface scoping, store-isolation semantics), (3) classification: exact-duplicate / merge-candidate / legitimately-separate, with evidence, (4) recommendations with proposed merge targets. Output lands as a report comment on this item; actionable consolidations are filed as follow-up tasks. No spec files are modified by the audit itself.
