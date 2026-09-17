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

## Acceptance

- [x] Diagnosed: `GetBySubdomain_WithoutFooterMessage_ReturnsNullFooterMessage` asserted on the seeded store's `FooterMessage` default (null) rather than state the test itself arranged; `GetBySubdomain_WithFooterMessage_ReturnsFooterMessage` mutated the seeded store via `ExecuteUpdateAsync` without resetting. Either could break if the seed default or test order changed.
- [x] Fixed: both footer-message tests now explicitly arrange the `FooterMessage` column (`SetProperty` to the expected value / to `null`) in their arrange phase, so each test is hermetic regardless of seed defaults or execution order.
- [x] Evidence: `PublicControllerTests` passed 3 consecutive full-class runs, the null-case test passes in isolation, and the full `tests/ArggonStores.Api.Tests` suite is green (1022/1022). Order dependence is gone because no test asserts on state it did not itself write (per-test `ResetDatabaseAsync` + reseed in `InitializeAsync` remains the baseline).
- [x] `dotnet build` at root: 0 errors.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #69

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #145: diagnóstico preciso — el test positivo mutaba el FooterMessage del seed sin resetear y el negativo dependía del default null del seed; ahora ambos arreglan su propio estado (ExecuteUpdateAsync explícito) — ningún test aserte sobre estado que no escribió. Nuance valioso documentado para task-issue-26: el fixture reseedea POR TEST (IAsyncLifetime por instancia), lo que hoy enmascara efectos de orden intra-clase en otras suites.
