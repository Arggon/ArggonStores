---
spec_id: test-suite-determinism-129
title: Test Suite Determinism
status: implemented
created: 2026-09-16
---

# Spec: Test Suite Determinism (test-suite-determinism-129)

## Purpose

A suite that passes locally but flakes on CI, on another locale, or on the 1st of the month trains developers to ignore red builds. This spec owns the stability rules that other specs depend on: date-independent test data, injectable time instead of wall-clock timers, deterministic synchronization (deadline-based waits and awaitable signals, never `Thread.Sleep`), stable element selection in bUnit tests, invariant-culture decimal assertions, and serialized access to process-wide static state (the `LocalStorage` JS-module cache) — all without giving up assembly-wide parallelism. Which tests must join the `LocalStorage` collection is specified in `spec_id` bunit-component-tests-019; the isolation and reset mechanism itself is specified here.

*Provenance: migrated from `openspec/specs/test-suite-determinism/spec.md` during the OpenSpec → ArggonManager governance migration (2026-09-16).*

## Synopsis

The full test suite SHALL pass on 10 consecutive `dotnet test` runs regardless of calendar date, machine load, or locale. Tests touching process-wide state SHALL serialize through the non-parallel `LocalStorage` collection (per-test reset, global parallelism still on), date-sensitive fixtures SHALL seed inside the queried window on every day of the month, and debounce timing SHALL be driven by an injected `TimeProvider` so `FakeTimeProvider.Advance` triggers persistence deterministically. Tests SHALL synchronize with deadline-based waits, awaitable group-join signals, and `WaitForAssertion`/`WaitForState` instead of fixed delays or immediate markup assertions; bUnit tests SHALL locate elements by stable attributes and fix invariant culture for decimal text. Cart-state flush failures SHALL be observable to tests instead of being silently swallowed.

## Acceptance criteria

### Requirement: Test suite passes deterministically
The full test suite SHALL pass on 10 consecutive full-suite runs (`dotnet test` with Docker running for Testcontainers PostgreSQL), regardless of the calendar day or wall-clock time at which it runs.

#### Scenario: Suite passes on any day of the month
- **WHEN** the full test suite runs on any calendar day (including days 1–14 of a month)
- **THEN** every test passes and no test failure depends on the current date

### Requirement: Shared static state is isolated across tests
Tests that touch process-wide mutable state SHALL be isolated so the state is never mutated concurrently or left contaminated between tests.

#### Scenario: Static LocalStorage cache never races
- **WHEN** any two tests that reach the static `LocalStorage` JS-module cache run
- **THEN** they run in the same non-parallel test collection and never execute concurrently

#### Scenario: Static state is reset per test
- **WHEN** a test leaves the static `LocalStorage` module cache pointing at a disposed mock
- **THEN** the next test observes a clean, reset state instead of the disposed mock

### Requirement: Global test parallelism remains enabled
Test-suite isolation SHALL be achieved per test collection (selective `DisableParallelization`), not by disabling parallelism for the whole assembly.

#### Scenario: Other collections still run in parallel
- **WHEN** the Web.Tests suite runs
- **THEN** test classes outside the LocalStorage isolation collection continue to run in parallel with each other

### Requirement: Stats test seed falls inside the tested window
The sales-stats integration test fixture SHALL seed sales at a timestamp inside the stats query window on every calendar day, so the test verifies the same data relationship regardless of when it runs.

#### Scenario: Seeded sales are inside the stats window
- **WHEN** `StatsBreakdown_MatchesSeededData` runs on any day of the month
- **THEN** the seeded sales fall within the `[current month start, now)` window and the assertions compare against the seeded data

### Requirement: Debounced persistence uses an injectable time source
Cart state persistence debouncing SHALL schedule its trailing-edge write through a timer created from an injected `TimeProvider` (via `TimeProvider.CreateTimer`), not through a directly constructed wall-clock timer, so that tests can drive debounce timing deterministically. Production behavior (debounce delay and trailing-edge restart semantics) SHALL remain unchanged when `TimeProvider.System` is supplied.

#### Scenario: Debounce does not fire before the delay elapses
- **WHEN** an item is added to the cart and fake time advances by less than the debounce delay (500 ms)
- **THEN** no persistence write occurs

#### Scenario: Debounce fires exactly once after the delay
- **WHEN** an item is added to the cart and fake time advances past the debounce delay (500 ms)
- **THEN** exactly one persistence write occurs containing the merged cart state

#### Scenario: Production keeps real-time debounce behavior
- **WHEN** cart state is constructed with `TimeProvider.System` in the running application
- **THEN** pending changes persist once after 500 ms of inactivity, identical to the previous behavior

### Requirement: Persistence assertions never rely on wall-clock timing
Tests asserting on debounced persistence SHALL trigger persistence via `FakeTimeProvider.Advance(...)` and awaited explicit flushes; they SHALL NOT depend on real elapsed time, real timer callbacks, or delays.

#### Scenario: Rapid concurrent adds merge deterministically under load
- **WHEN** `AddItem_RapidConcurrentAdds_MergeIntoSingleLine` runs within the full test suite under CPU load
- **THEN** the debounced write is triggered deterministically (fake time advanced + explicit flush) and the assertion observes exactly one persistence write

### Requirement: SignalR hub tests await server-side group membership before asserting delivery
Integration tests that verify group-targeted SignalR messages SHALL establish the client's server-side group membership deterministically — via an awaitable join signal (e.g., caller-side acknowledgment sent after `AddToGroupAsync` in `OnConnectedAsync`, or an explicit join invocation) — and SHALL NOT depend on the relative timing between `HubConnection.StartAsync()` completion and the server's `OnConnectedAsync` group join.

#### Scenario: Group message is delivered without a join race
- **WHEN** an `OrdersHubTests` test starts a hub connection, awaits the deterministic group-join signal, and the server sends to the store group
- **THEN** the client handler receives the message within its await deadline on every run, regardless of machine load

#### Scenario: Premature send is impossible by construction
- **WHEN** the test reaches the server-send step
- **THEN** the client's server-side group join has already completed (guaranteed by an awaited signal, not by sleep or optimistic timing)

### Requirement: Persistence flush failures are observable to tests
When an awaited explicit persistence flush encounters a persistence error, cart state SHALL expose the failure to the caller (or record it observably) instead of silently consuming the pending flag with no write and no signal; user-facing fire-and-forget persistence behavior SHALL remain unchanged.

#### Scenario: Failed flush does not masquerade as a successful no-op
- **WHEN** `PersistAsync` throws during an awaited explicit `FlushPendingPersistAsync` in a test
- **THEN** the test can observe the failure (via the exposed signal or error) instead of an empty writes collection with no diagnostic

### Requirement: Hub adapter tests use deadline-based waits, not fixed delays
Tests that await fire-and-forget adapter or event callbacks SHALL synchronize via a shared deadline-based wait helper (poll a deterministic condition until satisfied or a deadline expires) and SHALL NOT use fixed wall-clock delays for synchronization.

#### Scenario: PendingOrdersHubAdapter tests are load-independent
- **WHEN** `PendingOrdersHubAdapterTest` runs within the full test suite under CPU load
- **THEN** all assertions synchronize through the shared wait helper and pass without fixed delays

### Requirement: bUnit interaction tests wait for async re-renders before asserting
bUnit tests that trigger actions whose handlers perform async work (JS interop, `InvokeAsync(StateHasChanged)` from state-change events) SHALL synchronize assertions through `WaitForState`/`WaitForAssertion` (or deterministic completion signals such as `TaskCompletionSource`) and SHALL NOT assert immediately on `cut.Markup` after the triggering action.

#### Scenario: Increment click asserts on the settled render
- **WHEN** a bUnit test clicks a button whose handler may trigger an async re-render
- **THEN** the value assertion is wrapped in `WaitForAssertion` (or an equivalent deterministic wait) and passes on every run regardless of machine load

#### Scenario: LocalStorage-backed initialization asserts on settled state
- **WHEN** a bUnit test initializes a service backed by mocked localStorage interop and asserts on loaded items
- **THEN** the test waits until the state is settled via a deterministic wait mechanism and does not depend on interleaving between mocked interop completion and the assertion

### Requirement: bUnit interaction tests select elements by stable attributes
bUnit tests SHALL locate interactive elements via stable attributes (id, CSS class, or unique structural selector) and SHALL NOT select elements by icon text content (e.g., `TextContent.Contains("add")`), which breaks silently when icon or copy changes.

#### Scenario: Increment button is located stably
- **WHEN** `WeightEntryModalTest` clicks the weight increment button
- **THEN** the button is resolved by a stable id/class attribute, not by the text content of its icon

### Requirement: Decimal-dependent assertions run under fixed invariant culture
bUnit tests that assert on decimal values rendered as text SHALL execute under an explicitly fixed invariant culture so the decimal separator (`0.1` vs `0,1`) does not vary between developer machines and CI.

#### Scenario: Incremented weight renders as 0.1 in any locale
- **WHEN** `WeightEntryModalTest.IncrementButton_UpdatesInputText` runs on a machine with a comma-decimal locale
- **THEN** the test fixes the invariant culture explicitly and the `value="0.1"` assertion holds

### Verification checklist

- [ ] Test suite passes deterministically — scenarios below stay green
- [ ] Shared static state is isolated across tests — scenarios below stay green
- [ ] Global test parallelism remains enabled — scenarios below stay green
- [ ] Stats test seed falls inside the tested window — scenarios below stay green
- [ ] Debounced persistence uses an injectable time source — scenarios below stay green
- [ ] Persistence assertions never rely on wall-clock timing — scenarios below stay green
- [ ] SignalR hub tests await server-side group membership before asserting delivery — scenarios below stay green
- [ ] Persistence flush failures are observable to tests — scenarios below stay green
- [ ] Hub adapter tests use deadline-based waits, not fixed delays — scenarios below stay green
- [ ] bUnit interaction tests wait for async re-renders before asserting — scenarios below stay green
- [ ] bUnit interaction tests select elements by stable attributes — scenarios below stay green
- [ ] Decimal-dependent assertions run under fixed invariant culture — scenarios below stay green

