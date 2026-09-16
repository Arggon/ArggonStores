---
type: bug
status: in_progress
id: bug-dashboard-uses-hardcoded-hex-colors-violating-design-policy
title: Dashboard uses hardcoded hex colors violating design policy
assignee: Arggon
branch: fix/bug-dashboard-uses-hardcoded-hex-colors-violating-design-policy
parent: story-arggon-adoption
labels: [ux]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T23:41:19.418Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-bug-dashboard-uses-hardcoded-hex-colors-violating-design-policy
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/bug-dashboard-uses-hardcoded-hex-colors-violating-design-policy.md
  Leaves live only under a story. id is the filename stem: bug-dashboard-uses-hardcoded-hex-colors-violating-design-policy.
  CLI `arggon create bug dashboard-uses-hardcoded-hex-colors-violating-design-policy` adds the bug- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Dashboard uses hardcoded hex colors violating design policy

## Context

<!-- What went wrong / how to reproduce. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-16 @Arggon
Origen: ola W10 (task-refactor-specs-w10-blazor-ui, PR #98). `Pages/Dashboard.razor` es la única violación de la política cero-hex en .razor (scan completo): inline `#fef3c7`/`#92400e` (líneas 141-142) y sombras `rgba(26,111,255,0.07)` literales (líneas 73, 200). Migrar a tokens `@theme` per `DESIGN.md`/`spec-ui-design-foundation-134`.
