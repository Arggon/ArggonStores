---
type: bug
status: in_progress
id: bug-stock-version-bump-failure-leaves-stale-version-after-commit
title: Stock version bump failure leaves stale version after commit
assignee: Arggon
branch: fix/bug-stock-version-bump-failure-leaves-stale-version-after-commit
parent: story-arggon-adoption
labels: [reliability]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T22:46:55.382Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-bug-stock-version-bump-failure-leaves-stale-version-after-commit
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/bug-stock-version-bump-failure-leaves-stale-version-after-commit.md
  Leaves live only under a story. id is the filename stem: bug-stock-version-bump-failure-leaves-stale-version-after-commit.
  CLI `arggon create bug stock-version-bump-failure-leaves-stale-version-after-commit` adds the bug- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Stock version bump failure leaves stale version after commit

## Context

<!-- What went wrong / how to reproduce. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-16 @Arggon
Origen: ola W04 (task-refactor-specs-w04-cart-server, PR #91). `BumpAsync` del version-cache se hace await post-commit sin guard en `SaleService`/`OrderService` etc.: si el bump falla, la mutación ya está commiteada pero la versión queda stale y los clientes no se invalidan. `spec-stock-version-108` documenta el escenario como comportamiento real (gap verificado). Mitigar: retry/outbox del bump o degradación tolerante con log de alerta.
