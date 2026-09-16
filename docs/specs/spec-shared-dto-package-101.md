---
spec_id: shared-dto-package-101
title: Shared DTO Package
status: implemented
created: 2026-09-16
---

# Spec: Shared DTO Package (shared-dto-package-101)

## Purpose

Create a shared class library project (`ArggonStores.Shared`) containing canonical DTO definitions used by both the API and Blazor projects, eliminating type duplication across the solution. The spec covers three requirement groups: the shared library itself, the API as a consumer, and Blazor as a consumer.

_Absorbs `api-dto-consolidation-002` (API DTO consolidation) and `blazor-dto-migration-014` (Blazor DTO migration), consolidated 2026-09-16._

## Design

Migrated verbatim from `openspec/specs/shared-dto-package/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`shared-dto-package` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Shared class library exists at src/shared/ArggonStores.Shared/

The system SHALL have a `net10.0` class library project at `src/shared/ArggonStores.Shared/ArggonStores.Shared.csproj` containing canonical DTO definitions shared by the API and Blazor projects.

#### Scenario: Project compiles as class library
- **WHEN** `dotnet build` runs on `ArggonStores.Shared.csproj`
- **THEN** it SHALL produce a class library assembly with no errors

#### Scenario: No external NuGet dependencies
- **WHEN** inspecting the `.csproj` file
- **THEN** it SHALL have zero `<PackageReference>` entries (only `System.Text.Json` via the framework)

### Requirement: DTOs use record types with Guid IDs

All shared DTOs SHALL use `record` types with `Guid` for entity identifiers and `DateTime`/`DateTimeOffset` for date fields.

#### Scenario: ProductDto uses Guid for Id
- **WHEN** inspecting `ProductDto`
- **THEN** `Id` SHALL be `Guid` (not `string`)
- **AND** `CreatedAt` and `UpdatedAt` SHALL be `DateTime`

#### Scenario: LoginResponse uses Guid for User.Id
- **WHEN** inspecting `LoginResponse`
- **THEN** `User.Id` SHALL be `Guid`

### Requirement: DTOs organized by domain area

The shared project SHALL organize DTOs into category files matching the proposal's domain areas: Auth, Product, Sale, Store, Dashboard, Ecommerce, MercadoPago.

#### Scenario: Files map to domain areas
- **WHEN** listing files under `src/shared/ArggonStores.Shared/`
- **THEN** files SHALL include `Auth.cs`, `Product.cs`, `Sale.cs`, `Store.cs`, `Dashboard.cs`, `Ecommerce.cs`, `MercadoPago.cs`

### Requirement: Blazor-specific and API-only types stay local

Types that are only used by one side SHALL NOT be moved to Shared.

#### Scenario: ApiResponse stays in Blazor
- **WHEN** searching for `ApiResponse<T>` in Shared
- **THEN** it SHALL NOT exist there

#### Scenario: SearchRequest stays in API
- **WHEN** searching for `SearchRequest` in Shared
- **THEN** it SHALL NOT exist there

### Requirement: API consumer — API references Shared project

`ArggonStores.Application.csproj` SHALL add a `<ProjectReference>` to `src/shared/ArggonStores.Shared/ArggonStores.Shared.csproj`.

#### Scenario: Project reference exists
- **WHEN** inspecting `ArggonStores.Application.csproj`
- **THEN** it SHALL contain `<ProjectReference Include="..\..\shared\ArggonStores.Shared\ArggonStores.Shared.csproj" />`

### Requirement: API consumer — Duplicate DTOs removed from Application/DTOs/

All DTO types in `ArggonStores.Application/DTOs/` that are now defined in Shared SHALL be removed. API-only DTOs (requests not shared with Blazor) SHALL remain.

#### Scenario: Duplicate files deleted
- **WHEN** listing files in `ArggonStores.Application/DTOs/`
- **THEN** files that correspond to Shared types SHALL be deleted
- **AND** remaining files SHALL only include API-specific types like `SearchRequest`, `LogoutRequest`, `RefreshRequest`

#### Scenario: Application layer uses Shared types
- **WHEN** `dotnet build` runs on `ArggonStores.Application.csproj`
- **THEN** all imports SHALL resolve Shared types instead of deleted local types
- **AND** the build SHALL pass with no errors

### Requirement: API consumer — Inverted API → Blazor reference removed

`ArggonStores.Api.csproj` SHALL remove the `<ProjectReference>` to `ArggonStores.Web.csproj`.

#### Scenario: No Web reference in Api.csproj
- **WHEN** inspecting `ArggonStores.Api.csproj`
- **THEN** there SHALL be no `<ProjectReference>` to any Blazor project

#### Scenario: API builds without Web reference
- **WHEN** `dotnet build` runs on `ArggonStores.Api.csproj`
- **THEN** it SHALL produce no errors related to missing Blazor references

### Requirement: API consumer — Services in Application use Shared DTOs

Service classes in `ArggonStores.Application.Services` SHALL use Shared types for their method signatures and return types.

#### Scenario: StoreService returns shared StoreDto
- **WHEN** inspecting `StoreService.GetAllAsync()` signature
- **THEN** the return type SHALL reference `ArggonStores.Shared.StoreDto`
- **AND** not reference `ArggonStores.Application.DTOs.StoreDto`

### Requirement: API consumer — API controllers use Shared DTOs

Controller action parameters and return types in `ArggonStores.Api.Controllers` SHALL use Shared types.

#### Scenario: Controller uses shared LoginRequest
- **WHEN** inspecting `AuthController.Login(LoginRequest request)`
- **THEN** the `LoginRequest` parameter SHALL resolve from `ArggonStores.Shared`

### Requirement: Blazor consumer — Blazor references Shared project

`ArggonStores.Web.csproj` SHALL add a `<ProjectReference>` to `src/shared/ArggonStores.Shared/ArggonStores.Shared.csproj`.

#### Scenario: Project reference exists in Web.csproj
- **WHEN** inspecting `ArggonStores.Web.csproj`
- **THEN** it SHALL contain `<ProjectReference Include="..\..\shared\ArggonStores.Shared\ArggonStores.Shared.csproj" />`

### Requirement: Blazor consumer — Blazor Models/ duplicates are removed

All DTO types that now live in Shared SHALL be removed from `ArggonStores.Web/Models/`. The remaining types (`CartItem`, `ApiResponse<T>`, `ApiException`, `PaymentSubmitResult`, `StoreCartLine`) SHALL stay. The removed `ApiError` type SHALL NOT be referenced by this capability.

#### Scenario: Duplicate DTOs removed from Models/
- **WHEN** listing files in `ArggonStores.Web/Models/`
- **THEN** files SHALL only contain: `Cart.cs`, `CashShift.cs`, `Common.cs`, `PaymentResult.cs`, `StorefrontModels.cs` (types not shared)
- **AND** no file named after a Shared DTO (e.g., `Auth.cs`, `Product.cs`, `Sale.cs`, `Store.cs`, `Dashboard.cs`, `Inventory.cs`) SHALL exist in `Models/`

#### Scenario: Blazor builds with Shared types
- **WHEN** `dotnet build` runs on `ArggonStores.Web.csproj`
- **THEN** all imports that previously used `ArggonStores.Web.Models` for shared types SHALL resolve to `ArggonStores.Shared`
- **AND** the build SHALL pass with no errors

### Requirement: Blazor consumer — Blazor uses Guid IDs consistently

All components and services that previously used `string` for entity IDs SHALL use `Guid` after the migration.

#### Scenario: CartState uses Guid
- **WHEN** inspecting `CartState.AddItem` calls
- **THEN** `ProductId` SHALL be `Guid`
- **AND** cart item `ProductId` comparisons SHALL use `Guid` equality

#### Scenario: ProductSearch uses Guid for product IDs
- **WHEN** a product is selected from search results
- **THEN** `ProductDto.Id` SHALL be `Guid`

### Requirement: Blazor consumer — Blazor receives Shared types from API

The `ApiClient` SHALL deserialize API responses directly into Shared DTO types (using `Guid` and `DateTime` fields).

#### Scenario: GetAsync<ProductDto> deserializes Guid Id
- **WHEN** `ApiClient.GetAsync<ProductDto>` receives JSON with `"id": "guid-string"`
- **THEN** the deserialized `ProductDto.Id` SHALL be a valid `Guid`

#### Scenario: PostAsync<LoginRequest> sends Guid User.Id
- **WHEN** `ApiClient.PostAsync<LoginRequest>` serializes the request
- **THEN** `User.Id` SHALL be serialized as a Guid string

### Verification checklist

- [ ] Shared class library exists at src/shared/ArggonStores.Shared/ — scenarios below stay green
- [ ] DTOs use record types with Guid IDs — scenarios below stay green
- [ ] DTOs organized by domain area — scenarios below stay green
- [ ] Blazor-specific and API-only types stay local — scenarios below stay green
- [ ] API consumer — API references Shared project — scenarios below stay green
- [ ] API consumer — Duplicate DTOs removed from Application/DTOs/ — scenarios below stay green
- [ ] API consumer — Inverted API → Blazor reference removed — scenarios below stay green
- [ ] API consumer — Services in Application use Shared DTOs — scenarios below stay green
- [ ] API consumer — API controllers use Shared DTOs — scenarios below stay green
- [ ] Blazor consumer — Blazor references Shared project — scenarios below stay green
- [ ] Blazor consumer — Blazor Models/ duplicates are removed — scenarios below stay green
- [ ] Blazor consumer — Blazor uses Guid IDs consistently — scenarios below stay green
- [ ] Blazor consumer — Blazor receives Shared types from API — scenarios below stay green

