---
type: task
status: in_progress
id: task-issue-455
title: "issue #455: Redesign Pedidos table to responsive card list for mobile"
assignee: SebaRomeroX
parent: story-imported-issues
labels: [phase-4, ui]
created: "2026-09-19"
updated: "2026-09-19"
claimed_at: "2026-09-19T04:46:54.575Z"
issue: 455
---
### Problem

The Pedidos (Orders) manager screen used a traditional HTML `<table>` layout that doesn't adapt well to smaller screens. On mobile devices, the table columns become cramped and difficult to read, requiring horizontal scrolling.

### Solution

Replaced the `<table>` with a responsive card grid using the existing `Card` design system component.

**New layout:**
- **Mobile**: Single column, cards stack vertically
- **Tablet**: 2-column grid
- **Desktop**: 3-column grid

Each card displays:
- Customer name (with truncation tooltip) + order token
- Total amount (prominent, right-aligned)
- Order status + payment status badges
- Created date
- Action buttons (same functionality as before)

### Changes

| File | Change |
|------|--------|
| `src/blazor/ArggonStores.Web/Pages/Orders.razor` | Replaced `<table>` block with card grid; moved `PagerNav` outside with centered alignment |
| `tests/ArggonStores.Web.Tests/Pages/OrdersPageTest.cs` | Updated test selector from `tbody tr` to `[data-testid^='order-card-']` |
> imported from issue #455
