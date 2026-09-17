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

### Acceptance
- [x] Mobile (< 1024 px): the sales list renders as a vertical card list showing receipt #, cashier, status badge (Completada/Anulada), payment-method badge, total, and date; voided cards render at reduced opacity (`opacity-60`) with a strikethrough total and no action buttons.
- [x] Tapping a card opens the sale detail modal; print/void buttons sit in a `@onclick:stopPropagation` footer on non-voided cards so tapping them does not open the modal.
- [x] Desktop (≥ 1024 px): the table renders unchanged; table and card list are mutually exclusive per viewport (`hidden lg:block` / `block lg:hidden`), reusing the Dashboard stock-alerts / `spec-mobile-card-list-pattern-139` pattern.
- [x] Search input spans full width and date filters stack vertically below 1024 px (header breakpoint aligned from `md` to `lg` so the whole page switches at one breakpoint; `spec-sales-history-mobile-093` updated in the same PR).
- [x] Pagination is visible and functional for both views, driven by the same page state (inline Anterior/Siguiente markup kept — the PagerNav migration stays the known gap owned by `spec-shared-pager-navigation-102`).
- [x] Tests: 5 bUnit mobile-layout tests added to `SalesHistoryPageTest.cs` (both variants render, card content, tap-to-modal, action stopPropagation, voided card); `dotnet build` green; `dotnet test tests/ArggonStores.Web.Tests` 1053/1053 green; `arggon validate` + `arggon spec validate` ok.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #175: item mayormente stale (PR #410 ya habia aterrizado la card list bajo lg - el spec 093 decia implemented); los gaps reales cerrados: header unifica breakpoint a lg (antes md) y 5 tests del patron de variantes. Spec 093 actualizada in-PR con nota de alineacion (el body pedia <1024px sobre el md del spec - decision documentada). Trabajo heredado de sesion interrumpida continuado (tests que no compilaban por tipos de bUnit v2). 1053/1053.
