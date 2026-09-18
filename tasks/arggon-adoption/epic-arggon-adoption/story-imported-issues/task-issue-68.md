---
type: task
status: in_progress
id: task-issue-68
title: "issue #68: Nit: single-source storefront hero default tagline into a const"
assignee: Arggon
branch: feat/task-issue-68
parent: story-imported-issues
labels: []
created: "2026-09-16"
updated: "2026-09-18"
claimed_at: "2026-09-18T23:12:14.727Z"
issue: 68
worktree_path: /home/arggon/Projects/ArggonStores-task-issue-68
---
Found during #275.

The fallback copy "Directo del campo a tu mesa..." is an inline string literal in `Storefront.razor:34`. A `const string DefaultTagline` would keep it greppable and prevent drift with the bUnit substring assertions. Cosmetic.

Also optional: consolidate the duplicate `GetPublicStoreAsync` mock setup in `StorefrontPageTest` constructor vs the new `SetupStore` helper.

Labels suggested: tech-debt, priority-low

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #68
