---
type: task
status: in_progress
id: task-issue-69
title: "issue #69: Test fragility: PublicController footer-message tests depend on execution order (seeded fixture state)"
assignee: Arggon
branch: feat/task-issue-69
parent: story-imported-issues
labels: []
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T02:00:43.509Z"
issue: 69
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-69
---
Found during #275 (security + quality code review).

In `tests/ArggonStores.Api.Tests/Controllers/PublicControllerTests.cs`, `GetBySubdomain_WithFooterMessage_ReturnsFooterMessage` mutates the seeded store via `ExecuteUpdateAsync` without resetting; the null-case test passes because tests run in declaration order. Make the tests order-independent (explicitly reset/set the property in each test).

Labels suggested: test, tech-debt

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #69
