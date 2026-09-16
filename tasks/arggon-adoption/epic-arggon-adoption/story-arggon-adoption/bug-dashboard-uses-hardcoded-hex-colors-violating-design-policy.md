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

- [x] `Dashboard.razor:141` inline `background-color: #fef3c7` → `bg-warning-container` (new `--color-warning-container: #fef3c7` in `@theme`)
- [x] `Dashboard.razor:142` inline `color: #92400e` → `text-on-warning-container` (new `--color-on-warning-container: #92400e` in `@theme`)
- [x] `Dashboard.razor:73,200` `shadow-[0_4px_24px_rgba(26,111,255,0.07)]` → `shadow-card-soft` (new `--shadow-card-soft: 0px 4px 24px color-mix(in srgb, var(--color-primary) 7%, transparent)` — preserves exact geometry, tint derived from `--color-primary` per DESIGN.md tinted-shadow rule)
- [x] Zero-hex scan over `src/**/*.razor`: no remaining hex/rgba color literals in any .razor file (only false positives from issue-number comments like `#265`)
- [x] `npm run build:css` regenerated `wwwroot/css/app.css`; all three utility classes present in output
- [x] bUnit test `LowStockBanner_UsesDesignTokenClasses_NotInlineStyles` asserts token classes render and hex literals are gone
- [x] `dotnet build` 0 errors; `dotnet test tests/ArggonStores.Web.Tests` 905/905 passed

## Notes

### 2026-09-16 @Arggon
Origen: ola W10 (task-refactor-specs-w10-blazor-ui, PR #98). `Pages/Dashboard.razor` es la única violación de la política cero-hex en .razor (scan completo): inline `#fef3c7`/`#92400e` (líneas 141-142) y sombras `rgba(26,111,255,0.07)` literales (líneas 73, 200). Migrar a tokens `@theme` per `DESIGN.md`/`spec-ui-design-foundation-134`.

### 2026-09-16 @Arggon
Review verdict (coordinator): APPROVED. PR #124: mapping literal→token completo (#fef3c7→bg-warning-container, #92400e→text-on-warning-container — paleta warning M3-style nueva; rgba glow→shadow-card-soft con color-mix desde --color-primary, geometría exacta). Re-scan cero-hex limpio en todos los .razor. CSS regenerado con build:css y utilities verificadas en output. Guard bUnit anti-regresión. 905/905.
