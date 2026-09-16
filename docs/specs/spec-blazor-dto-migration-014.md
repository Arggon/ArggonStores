---
spec_id: blazor-dto-migration-014
title: Blazor DTO Migration
status: implemented
created: 2026-09-16
---

# Spec: Blazor DTO Migration (blazor-dto-migration-014)

## Purpose

Migrate the Blazor WASM frontend to consume DTOs from `ArggonStores.Shared`, remove local `Models/` duplicates, update `ApiClient` and services for `Guid`/`DateTime` consistency, and ensure all components use Shared types.

## Design

Migrated verbatim from `openspec/specs/blazor-dto-migration/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`blazor-dto-migration` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Blazor references Shared project

`ArggonStores.Web.csproj` SHALL add a `<ProjectReference>` to `src/shared/ArggonStores.Shared/ArggonStores.Shared.csproj`.

#### Scenario: Project reference exists
- **WHEN** inspecting `ArggonStores.Web.csproj`
- **THEN** it SHALL contain `<ProjectReference Include="..\..\shared\ArggonStores.Shared\ArggonStores.Shared.csproj" />`

### Requirement: Blazor Models/ duplicates are removed

All DTO types that now live in Shared SHALL be removed from `ArggonStores.Web/Models/`. The remaining types (`CartItem`, `ApiResponse<T>`, `ApiException`, `PaymentSubmitResult`, `StoreCartLine`) SHALL stay. The removed `ApiError` type SHALL NOT be referenced by this capability.

#### Scenario: Duplicate DTOs removed from Models/
- **WHEN** listing files in `ArggonStores.Web/Models/`
- **THEN** files SHALL only contain: `Cart.cs`, `CashShift.cs`, `Common.cs`, `PaymentResult.cs`, `StorefrontModels.cs` (types not shared)
- **AND** no file named after a Shared DTO (e.g., `Auth.cs`, `Product.cs`, `Sale.cs`, `Store.cs`, `Dashboard.cs`, `Inventory.cs`) SHALL exist in `Models/`

#### Scenario: Blazor builds with Shared types
- **WHEN** `dotnet build` runs on `ArggonStores.Web.csproj`
- **THEN** all imports that previously used `ArggonStores.Web.Models` for shared types SHALL resolve to `ArggonStores.Shared`
- **AND** the build SHALL pass with no errors

### Requirement: Blazor uses Guid IDs consistently

All components and services that previously used `string` for entity IDs SHALL use `Guid` after the migration.

#### Scenario: CartState uses Guid
- **WHEN** inspecting `CartState.AddItem` calls
- **THEN** `ProductId` SHALL be `Guid`
- **AND** cart item `ProductId` comparisons SHALL use `Guid` equality

#### Scenario: ProductSearch uses Guid for product IDs
- **WHEN** a product is selected from search results
- **THEN** `ProductDto.Id` SHALL be `Guid`

### Requirement: Blazor receives Shared types from API

The `ApiClient` SHALL deserialize API responses directly into Shared DTO types (using `Guid` and `DateTime` fields).

#### Scenario: GetAsync<ProductDto> deserializes Guid Id
- **WHEN** `ApiClient.GetAsync<ProductDto>` receives JSON with `"id": "guid-string"`
- **THEN** the deserialized `ProductDto.Id` SHALL be a valid `Guid`

#### Scenario: PostAsync<LoginRequest> sends Guid User.Id
- **WHEN** `ApiClient.PostAsync<LoginRequest>` serializes the request
- **THEN** `User.Id` SHALL be serialized as a Guid string

### Verification checklist

- [ ] Blazor references Shared project — scenarios below stay green
- [ ] Blazor Models/ duplicates are removed — scenarios below stay green
- [ ] Blazor uses Guid IDs consistently — scenarios below stay green
- [ ] Blazor receives Shared types from API — scenarios below stay green

