---
name: dotnet-testing
description: "Use when asked to \"write tests\" or \"add a test\" for ArggonStores Domain, Application, Api, Blazor Web, or E2E journeys, and when a test is flaky, skipped, or not executing; covers xUnit, Testcontainers, bUnit, Playwright, coverage gates, and TRX proof."
---

# .NET testing — ArggonStores

Prove behavior at the narrowest harness that can observe it. A test that
cannot fail when the behavior breaks is decoration, not evidence.

## Measured stack (verify before asserting)

Re-read `Directory.Packages.props` and the three test csproj files before
citing a version; measured 2026-12-15 on `net11.0` everywhere:

- xUnit **2.9.3**, `xunit.runner.visualstudio` 4.0.2, `Microsoft.NET.Test.Sdk` 18.13.0, Moq 4.21.0.
- `Testcontainers.PostgreSql` 4.17.0 (Api.Tests only), `postgres:16`.
- `Microsoft.AspNetCore.Mvc.Testing` 11.0.1, `Aspire.Hosting.Testing` 17.0.1.
- bUnit **2.15.2** (Web.Tests only). Playwright 1.66.0 + Playwright.Xunit 1.66.0 + Deque.AxeCore.Playwright 4.14.0 (E2E only).
- coverlet.collector 10.1.1. `Microsoft.Extensions.TimeProvider.Testing` 11.1.0 for fake clocks.
- Baseline counts (B4): Api.Tests 445 cs files / Fact 3042 / Theory 279; Web.Tests 249 / 2194 / 168; E2E 61 / 10. Total Fact 5297, Theory 457.

## Where tests go

| Code under test | Home | Harness |
|---|---|---|
| Domain rules, Application services | `tests/ArggonStores.Api.Tests/` (references Domain, Application, Infrastructure, Api) | Plain xUnit + Moq; DB-backed cases lease the shared Postgres container |
| Controllers, filters, hubs, rate limiting | `tests/ArggonStores.Api.Tests/Controllers/`, `Hubs/` | `WebApplicationFactory<Program>` (measured: widespread) |
| Migrations, tenant filter, SQL scripts | `tests/ArggonStores.Api.Tests/` (`Migrations/`, `Tenancy/`) | Testcontainers Postgres; real provider, never InMemory for these |
| Blazor components/pages/services | `tests/ArggonStores.Web.Tests/` | bUnit `BunitContext` (135 files); services without rendering may stay plain xUnit + Moq |
| Real browser journeys, AppHost topology | `tests/ArggonStores.E2E.Tests/` | Playwright `PageTest` base, serial `E2E` collection, one Aspire AppHost fixture |

There are no separate Domain.Tests/Application.Tests projects; do not invent
one for a single test. Slice by feature folder inside the owning test project.

## Fact vs Theory

- `[Fact]`: one behavior, one arrangement. Default choice.
- `[Theory]` + `InlineData`: the same assertion over a table of inputs (valid/invalid boundaries, every status code, every culture). InlineData dominates today (Api 1115, Web 594, E2E 26).
- `MemberData`/`ClassData` only when rows need factories or shared generated cases (26 + 1 uses today); never for literals.
- One Theory row = one independent case. A row must fail on its own when its input breaks; no shared mutable arrangement across rows.

## Categories and traits

- E2E classes carry `[Trait("Category", "E2E")]` (24 trait lines measured). Filter with `--filter "Category!=E2E"` for the fast suite, `Category=E2E` for browser runs.
- The only other category today is `ArcaSmoke` (1 line, Api.Tests homologation smoke). Add a category only when a filter needs to select or exclude a whole class of tests; do not trait single tests for decoration.
- Web.Tests has zero traits today; `--filter "Category!=E2E"` does not subdivide it. VSTest `FullyQualifiedName~X` is the selector there.

## Harnesses

- **WebApplicationFactory** for single-API functional tests: real pipeline, real auth/rate-limit/error shapes. Configure via `WithWebHostBuilder`; allow redirects explicitly (`AllowAutoRedirect = false`) when asserting status codes.
- **Testcontainers (Api.Tests only)**: one static shared container (`Common/SharedPostgreSqlContainer.cs`, `PostgreSqlBuilder("postgres:16")`), per-test databases by name via `GetConnectionString(databaseName)`, leased through `SharedPostgreSqlContainerLease : IAsyncLifetime`. Reuse the lease/fixture; never start a container per test or per class.
- **Aspire full topology**: `DistributedApplicationTestingBuilder.CreateAsync<...>()` builds the real AppHost (measured in `E2EAppHostFixture.cs:32` and `AppHostDevPosPortTests.cs:45`); get clients with `app.CreateHttpClient("api")` (measured :18) instead of hardcoding ports. `GetEndpoint("pos")` (:16) is the current manual endpoint read — prefer `CreateHttpClient` for new code.
- **E2E_TEST gate**: upstream eShopSupport branches disposable volumes/seed data on `E2E_TEST=true`. Adopt the same explicit flag for test-only AppHost data; verify locally whether AppHost already reads it before asserting it does.
- **bUnit**: derive from `BunitContext`, register the same fakes production uses, assert rendered markup, clicks, navigation (`BunitNavigationManager`), and loading/empty/error branches. Baseline is Loose-heavy (measured again: Loose 73, Strict 14) — new code that exercises a JS contract (barcode, receipt print, bricks, storage modules) uses `JSRuntimeMode.Strict` with explicit `Setup<IJSObjectReference>` expectations, never Loose accept-anything and never a hand-rolled `FakeJsRuntime`.
- **Playwright E2E**: derive from `PlaywrightPageTestBase : PageTest`, stay in the serial `E2E` collection (one AppHost), use locator auto-waiting and scoped Axe rules per test (label, contrast, select-name), not blanket sweeps. Tracing is opt-in via `E2E_TRACE`; startup timeout is 5 min on CI / 30 s locally, assertion timeout 30 s default (`E2E_ASSERTION_TIMEOUT_SECONDS`).

## What to assert

- Observable behavior: status code, body shape, rendered text, persisted row — never internal mock call counts alone, never re-implemented production logic as its own oracle.
- Store isolation: a second store's data is invisible and unmutable through every path (tenant query filter, `[RequireStore]`, hub scope); include the null-tenant construction case as a failing-or-throwing expectation, not a silent pass.
- Money/stock invariants: totals recomputed server-side, stock never negative, movements sum to the sale, cash-shift open/close arithmetic; assert the stored rows, not just the response DTO.
- Concurrency: two contexts saving the same stock/cash row — second save conflicts on the token (`xmin`/`IsRowVersion`), then the unified refresh-from-database-and-retry shape either succeeds with correct final stock or returns the one conflict outcome. One test per divergent catch site is a smell; test the shared shape.
- Idempotency: duplicate submit (same external id / future `Idempotency-Key`) creates one sale and returns the existing result; webhook redelivery inserts once.
- Error shape: assert the central ProblemDetails/RFC 9457 contract (status, title, detail, traceId) once it lands — today the 500 handler and plain `Conflict()`/`NotFound()` results are known partial shapes (B3), so assert current shape explicitly and update in the same change that centralizes the mapper; never assert a shape this codebase does not produce.
- Rate limiting, auth, and anonymous-surface tests go through `WebApplicationFactory`, not service-level mocks.

## Flake and skip policy

- **No handwritten retry loops in new tests.** Legacy loops exist (keyboard burst attempts = 3 with fixed 500 ms waits, login seeding retrying 429 up to 5 times, CI retrying the whole E2E run once with traces) — treat them as debt to investigate, not precedent. Replace fixed `Task.Delay` waits with waits on the actual condition: Playwright locator expectations, `BunitContext.WaitForAssertion`, polled state with timeout (the `TestWait` helper pattern).
- A flaky test gets a root-cause investigation (timing, parallel collection, shared container/DB, culture, clock) or an issue — never a retry wrapper, never a bare skip. **There is no quarantine process or flaky trait today; flag that gap explicitly instead of inventing one silently.**
- Skips today: **zero** (measured: `rg -n 'Skip\s*=' tests` exits 1). New `[Fact(Skip = ...)]`/`[Theory(Skip = ...)]` requires the reason in the skip text plus a linked issue and the condition that un-skips it. Un-skipping requires per-test TRX proof of execution — an exit code alone never proves a test ran (xUnit adaptation of the upstream unskip rule).
- Parallelism guards are explicit today (serial `E2E` collection, `CultureSensitiveCollection` with `DisableParallelization`, non-parallel container-concurrency collection). New shared-state tests join a named non-parallel collection instead of hoping.

## Coverage gates

- Gate today: **Domain >= 0.70, Application >= 0.50** line coverage (`ci.yml` minima; `coverlet.runsettings` includes only `[ArggonStores.Domain]*,[ArggonStores.Application]*`).
- Web, Infrastructure, Shared, and Api are **filtered out of measurement** even though Web.Tests exercises Web code. That is an open product decision (S69): either extend the include list and thresholds or record the two-assembly scope as explicit. Never claim "Web is coverage-gated" and never lower a threshold to make a change pass.
- New tests must not add build warnings: baseline build carries 167 warnings concentrated in Web.Tests (67) and Api.Tests (33) (B1). A warning in new test code is a defect in the change.

## Running tests — never trust the exit code alone

- Fast suite: `dotnet test --filter "Category!=E2E"`
- One class: `dotnet test tests/ArggonStores.Api.Tests --filter "FullyQualifiedName~TenantQueryFilterTests"`
- E2E only: `dotnet test tests/ArggonStores.E2E.Tests --filter "Category=E2E"`
- With coverage: add `--settings coverlet.runsettings --results-directory <dir> --logger "trx;LogFileName=<dir>/api.trx"` (mirror `ci.yml`).
- **Concurrent-local runs (S67): never trust the console or exit code.** `concurrent-local.runsettings` can print `Passed!` and exit 0 with ~172-182 tests unscheduled. Always run through `scripts/test-with-trx-guard.sh --settings concurrent-local.runsettings --filter "Category!=E2E"` and read the TRX: `ResultSummary/@outcome` must be `Completed` and `Counters.executed == Counters.total`. Routine single runs during bug fixing stay plain `dotnet test`; the guard is for the concurrent-local settings specifically. TRX files are evidence to read, not deliverables: always pass `--results-directory` under a gitignored path (e.g. `TestResults/`) or temp — never a `.trx` at the repo root — and delete any stray `.trx` before finishing; report its counters in the summary instead of leaving the file.

## Anti-patterns

- Sleeping then asserting; retry-until-green loops; `Task.Delay` as synchronization.
- Loose JSInterop for a component whose JS call is the behavior; hand-rolled `IJSRuntime` fakes duplicating bUnit Strict mode.
- Asserting mock interactions without asserting the persisted/rendered outcome.
- Per-test containers, shared mutable databases without per-test database names, hardcoded ports in E2E.
- Skipping to green, lowering coverage minima, editing runsettings to hide a failure.
- Production seams added silently: `DateTime.Now` to `TimeProvider` or filesystem abstractions in production code require explicit opt-in for that change (testability split, A1 Finding 27); tests use the already-registered `TimeProvider.System` seam and fake clocks via `Microsoft.Extensions.TimeProvider.Testing`.

## Sources

- https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-test/skills/dotnet-test-runner/SKILL.md
- https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/plugins/dotnet-test/skills/test-review/SKILL.md
- https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/agentic-workflows/unskip-closed-tests/README.md
- https://github.com/microsoft/aspire/blob/167f725b7aed33b6f088bf1dbed1a4866f850cb1/src/Aspire.Hosting.Testing/DistributedApplicationTestingBuilder.cs
- https://github.com/microsoft/aspire/blob/167f725b7aed33b6f088bf1dbed1a4866f850cb1/src/Aspire.Hosting.Testing/DistributedApplicationHostingTestingExtensions.cs
- https://github.com/dotnet/eShopSupport/blob/1a772ff84f750167c020fc8b678b7433290ba783/src/AppHost/Program.cs
- https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/blazor/javascript-interoperability/index.md
- https://github.com/dotnet/AspNetCore.Docs/blob/fcb4b29786ecd07117f66423580ffed35dbd8ccb/aspnetcore/fundamentals/error-handling-api.md
