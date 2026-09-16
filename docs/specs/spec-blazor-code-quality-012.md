---
spec_id: blazor-code-quality-012
title: Blazor Code Quality
status: implemented
created: 2026-09-16
---

# Spec: Blazor Code Quality (blazor-code-quality-012)

## Purpose

# blazor-code-quality Specification

Maintainability and WASM-safety rules for Blazor components and services: code-behind for large components, library-based JWT parsing, async-only JavaScript interop, and one-service-per-file organization.

## Design

Migrated verbatim from `openspec/specs/blazor-code-quality/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`blazor-code-quality` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Large components use code-behind
Any Blazor component whose `@code` block exceeds 200 lines MUST be implemented as a `.razor` markup file plus a partial code-behind class in a `.razor.cs` file. The code-behind MUST contain all component logic (fields, methods, lifecycle hooks) that was previously in the inline `@code` block, and the rendered markup and routing MUST remain unchanged.

#### Scenario: Component with oversized code block is split
- **WHEN** a component's inline `@code` block is longer than 200 lines
- **THEN** the logic is moved into a partial code-behind `.razor.cs` class
- **AND** the `.razor` file keeps only markup and the `@code` block is removed
- **AND** the rendered HTML and the route remain identical

#### Scenario: Small component is left as-is
- **WHEN** a component's inline `@code` block is 200 lines or fewer
- **THEN** the component is not required to extract a code-behind

### Requirement: JWT parsed with a library
The Blazor client MUST parse the access token's expiry using a standard JWT library rather than manually decoding the base64 payload. `AuthState` MUST derive the refresh delay from the token's expiry claim using `Microsoft.IdentityModel.JsonWebTokens.JsonWebTokenHandler.ReadJsonWebToken`.

#### Scenario: Refresh delay derived from token expiry
- **WHEN** `AuthState.GetRefreshDelay` is called with a valid access token
- **THEN** it returns a delay proportional to the token's remaining lifetime
- **AND** the expiry is read via `JsonWebTokenHandler`, not manual base64

#### Scenario: Malformed or missing expiry token
- **WHEN** the access token has no readable expiry claim or is malformed
- **THEN** `GetRefreshDelay` returns the default delay without throwing

### Requirement: Async-only JavaScript interop
State containers MUST NOT cast `IJSRuntime` to the synchronous `IJSInProcessRuntime`. All browser storage access MUST use the async `IJSRuntime.InvokeAsync` API. `LocalStorage` MUST accept `IJSRuntime`, and `CartState` and `AuthState` MUST hold `IJSRuntime` without a cast.

#### Scenario: CartState persists cart without sync interop
- **WHEN** `CartState` reads or writes cart storage
- **THEN** it uses `IJSRuntime.InvokeAsync` through `LocalStorage`
- **AND** no cast to `IJSInProcessRuntime` is present

#### Scenario: AuthState accesses storage without sync interop
- **WHEN** `AuthState` reads or writes tokens and user data
- **THEN** it uses `IJSRuntime.InvokeAsync` through `LocalStorage`
- **AND** no cast to `IJSInProcessRuntime` is present

### Requirement: One service class per file
Each Blazor service class MUST be declared in its own file. `CategoryService` MUST be located in its own `CategoryService.cs` and MUST NOT be declared inside `ProductService.cs`. Its public contract and behavior MUST remain unchanged.

#### Scenario: CategoryService is isolated
- **WHEN** inspecting the Services folder
- **THEN** `CategoryService` is declared in `CategoryService.cs`
- **AND** `ProductService.cs` declares no `CategoryService` class

#### Scenario: Existing consumers unaffected
- **WHEN** a consumer injects `ICategoryService`
- **THEN** it resolves to the same `CategoryService` implementation as before

### Requirement: Checkout page injection cap

The POS checkout page MUST inject no more than 5 services. Checkout orchestration concerns SHALL be accessed through the checkout facade, and the only direct injections remaining SHALL be the facade plus cart state, barcode scanning, product lookup, and auth state; JS runtime and timezone concerns SHALL live in child components.

#### Scenario: Injection count is within the cap

- **WHEN** the checkout page is inspected
- **THEN** it injects at most 5 services, one of which is the checkout facade

#### Scenario: Dead injections are removed

- **WHEN** a service is injected in the checkout page but never used in its code-behind or markup
- **THEN** the injection is removed

#### Scenario: Facade dependency budget

- **WHEN** the checkout facade implementation is inspected
- **THEN** it depends on no more than 5 other services

### Verification checklist

- [ ] Large components use code-behind — scenarios below stay green
- [ ] JWT parsed with a library — scenarios below stay green
- [ ] Async-only JavaScript interop — scenarios below stay green
- [ ] One service class per file — scenarios below stay green
- [ ] Checkout page injection cap — scenarios below stay green

