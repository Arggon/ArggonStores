---
type: task
status: in_progress
id: task-issue-16
title: "issue #16: Sales history table needs mobile layout"
assignee: Arggon
branch: feat/task-issue-16
parent: story-imported-issues
labels: [phase-4, ui]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T09:04:14.907Z"
issue: 16
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-16
---
### Problem
The Sales History page renders a 7-column table on all screen sizes. On mobile, this forces horizontal scrolling — managers can't review transactions on the go without lateral scroll.

### Solution
Replace the table with a card-list layout on viewports below 1024px (same pattern as the Dashboard stock alerts). Desktop layout stays unchanged.

**Mobile (< 1024px):**
- Vertical card list with: receipt #, cashier, status badge, payment method, total, date
- Tap card → opens sale detail modal
- Action buttons (print/void) with `stopPropagation`
- Search input goes full-width; filters stack vertically
- Pagination shared with desktop view

**Desktop (≥ 1024px):** No changes.

### Scope
- Single file: `SalesHistory.razor`
- No API changes, no new dependencies
- No breaking changes

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #16
