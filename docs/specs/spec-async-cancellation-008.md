---
spec_id: async-cancellation-008
title: Async Cancellation
status: implemented
created: 2026-09-16
---

# Spec: Async Cancellation (async-cancellation-008)

## Purpose

Ensure every asynchronous service method (API and Blazor) accepts and propagates a `CancellationToken` through the full call chain so abandoned requests stop consuming server resources.

## Design

Migrated verbatim from `openspec/specs/async-cancellation/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`async-cancellation` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Async API service methods accept CancellationToken
Every async method in the API application services SHALL accept a `CancellationToken` parameter (defaulting to `CancellationToken.None`) and SHALL propagate it to all awaited repository, database, and HTTP operations in the call chain.

#### Scenario: Service method propagates cancellation token
- **WHEN** an API controller invokes an async service method
- **THEN** the service method SHALL accept and propagate the `CancellationToken` to each repository or I/O operation it awaits
- **AND** if the token is cancelled during execution, the operation SHALL stop promptly and the controller SHALL observe the cancellation

### Requirement: Controllers propagate RequestAborted
Every API controller action that calls an async service method SHALL pass `HttpContext.RequestAborted` as the `CancellationToken`.

#### Scenario: Abandoned request cancels the operation
- **WHEN** a client disconnects while a request is in flight
- **THEN** the controller SHALL pass `HttpContext.RequestAborted` to the service
- **AND** the underlying query SHALL be cancelled rather than continuing to consume server resources

### Requirement: Blazor service methods accept CancellationToken
Every async method in the Blazor services SHALL accept a `CancellationToken` parameter (defaulting to `CancellationToken.None`) and SHALL propagate it through `ApiClient` to the underlying HTTP calls.

#### Scenario: Blazor service flows cancellation to HTTP
- **WHEN** a Blazor component cancels an in-flight service call
- **THEN** the Blazor service SHALL propagate the token to the `ApiClient` HTTP request
- **AND** the HTTP request SHALL be cancelled so the component does not process stale results

### Requirement: Query cache honors cancellation
The Blazor `QueryCacheService` SHALL support cancellation so that a cancelled fetch does not populate the cache with stale data and does not retry.

#### Scenario: Cancelled fetch is not cached
- **WHEN** a cache miss fetch is cancelled before it completes
- **THEN** the cache SHALL NOT store the result
- **AND** no retry SHALL be scheduled

### Requirement: Async methods honor the cancellation token (no sync-under-async)
Every method declared `async` in production code SHALL perform real asynchronous work and SHALL pass its `CancellationToken` to the underlying I/O operation it awaits. A method whose body contains no asynchronous operation SHALL NOT be declared `async`, and SHALL NOT accept a `CancellationToken` it ignores. The sync-under-async anti-pattern (async signature returning `Task.CompletedTask`/`Task.FromResult` after synchronous work) is forbidden in production code.

#### Scenario: Repository add honors the token
- **WHEN** `CartRepository.AddItemsAsync` is invoked with a `CancellationToken`
- **THEN** it SHALL use the EF `AddRangeAsync(items, cancellationToken)` variant
- **AND** it SHALL cancel the add operation when the token is cancelled

#### Scenario: Repository remove is synchronous change-tracker staging
- **WHEN** `CartRepository.RemoveItems` only stages removals in the change tracker (`RemoveRange`, no database I/O)
- **THEN** it SHALL be declared as a synchronous method with no async signature and no ignored `CancellationToken`
- **AND** its caller SHALL invoke it without `await`
- **AND** cancellation of the eventual database write SHALL remain honored via the enclosing `SaveChangesAsync(cancellationToken)`

#### Scenario: In-memory cache invalidation is synchronous
- **WHEN** `ReceiptService.InvalidateCacheAsync` only removes an entry from the in-memory cache
- **THEN** it SHALL be declared as a synchronous method with no async signature and no ignored `CancellationToken`
- **AND** its callers SHALL be updated to invoke it without `await`

#### Scenario: Snapshot read is synchronous
- **WHEN** `PendingOrdersHubAdapter.GetPending` only returns a snapshot held under a lock
- **THEN** it SHALL be declared as a synchronous method with no async signature and no ignored `CancellationToken`
- **AND** its callers SHALL be updated to invoke it without `await`

#### Scenario: Early-return paths remain legitimate
- **WHEN** a method uses `Task.CompletedTask` or `Task.FromResult` as an early return while another branch performs real asynchronous work
- **THEN** the early-return pattern SHALL be preserved
- **AND** the asynchronous branch SHALL still propagate the `CancellationToken` to its underlying I/O operation

### Requirement: Health-check async signature is interface-mandated
The `Task` signature of health check implementations is dictated by the `IHealthCheck` interface and is exempt from the sync-under-async rule.

#### Scenario: Health check returns synchronously
- **WHEN** a `MercadoPagoHealthCheck` computes its result without I/O
- **THEN** it SHALL return the result via `Task.FromResult` as required by the `IHealthCheck` contract
- **AND** this SHALL NOT be treated as a sync-under-async violation

### Verification checklist

- [ ] Async API service methods accept CancellationToken — scenarios below stay green
- [ ] Controllers propagate RequestAborted — scenarios below stay green
- [ ] Blazor service methods accept CancellationToken — scenarios below stay green
- [ ] Query cache honors cancellation — scenarios below stay green
- [ ] Async methods honor the cancellation token (no sync-under-async) — scenarios below stay green
- [ ] Health-check async signature is interface-mandated — scenarios below stay green

