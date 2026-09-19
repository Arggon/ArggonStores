---
type: task
status: in_progress
id: task-keybinding-registry-expand-usage-observe-handler-faults
title: "Keybinding registry: expand usage, observe handler faults"
assignee: Arggon
branch: feat/task-keybinding-registry-expand-usage-observe-handler-faults
parent: story-arggon-adoption
labels: []
created: "2026-09-16"
updated: "2026-09-19"
claimed_at: "2026-09-19T16:33:27.373Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-keybinding-registry-expand-usage-observe-handler-faults
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-keybinding-registry-expand-usage-observe-handler-faults.md
  Leaves live only under a story. id is the filename stem: task-keybinding-registry-expand-usage-observe-handler-faults.
  CLI `arggon create task keybinding-registry-expand-usage-observe-handler-faults` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Keybinding registry: expand usage, observe handler faults

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] Dispatch fault isolation: `CommandRegistry.DispatchAsync` awaits the winning handler inside a fault boundary — handler exceptions are logged at warning level, the keypress stays consumed (no cascade to lower-priority handlers, no legacy-event fallback for the same keypress), and a throwing `canExecute` is treated as not executable (spec 059 requirement + tests).
- [x] Remaining keyboard.js-forwarded keys (arrows, Delete/Backspace, Ctrl+Shift+1..9) route through the registry; legacy events fire only for unconsumed keypresses; PosLayout's async void handlers removed (spec 059 known gap closed).
- [x] Inline Escape-only handlers migrated where the registry listener is reachable: ShiftBadgePopover and CloseShiftScreen (priority 100, visibility-gated canExecute); Enter-to-confirm and input-context keys stay local, documented in spec 059.
- [x] Off-registry surfaces (ModalSheet/modalDialog.js, inventory modals, storefront/marketplace) documented as deliberate; listener-lifecycle extension beyond PosLayout flagged as follow-up candidate in the item comment.
- [x] Specs 059/060 updated in the same PR; full ArggonStores.Web.Tests suite green; `arggon validate` ok.

## Notes

### 2026-09-16 @Arggon
Origen: ola W09 (PR #97). `spec-keybinding-registry-059`: solo Escape pasa por el registry; `DispatchAsync` ejecuta handlers fire-and-forget (excepciones de handler no observadas). Evaluar migrar los demás atajos al registry y envolver el dispatch con logging/aislamiento. Relacionado: `spec-keyboard-navigation-060` (prioridades, checkout 100).
