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

## Synopsis

`src/shared/ArggonStores.Shared/` is a dependency-free `net10.0` class library whose `record` DTOs (Guid identifiers, `DateTime`/`DateTimeOffset` fields) are the single canonical definition consumed by both the API (Application layer) and Blazor; neither side keeps its own copy of a shared type, and the inverted API → Blazor project reference is gone. DTOs are organized into domain-area directories (Account, Auth, Cart, CashShift, Inventory, Payment, Products, Sales, Store), and single-side types stay local: Blazor keeps its client-only models in `Models/Common.cs`, and API-only requests (e.g., marketplace `SearchRequest`) stay in the Application layer. Deserialization binds API responses directly onto Shared types, so a Guid `id` on the wire becomes a `Guid` property on the client. A type removed or renamed in Shared breaks both consumers at compile time, so drift between the two sides fails the build rather than surfacing at runtime.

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

The shared project SHALL organize DTOs into directories matching the domain areas: Account, Auth, Cart, CashShift, Inventory, Payment, Products, Sales, Store.

#### Scenario: Directories map to domain areas
- **WHEN** listing directories under `src/shared/ArggonStores.Shared/`
- **THEN** they SHALL include `Account/`, `Auth/`, `Cart/`, `CashShift/`, `Inventory/`, `Payment/`, `Products/`, `Sales/`, and `Store/`
- **AND** each domain's DTO file (e.g., `Auth/Auth.cs`, `Products/Product.cs`, `Sales/Dashboard.cs`, `Payment/MercadoPago.cs`) lives inside its area

### Requirement: Blazor-specific and API-only types stay local

Types that are only used by one side SHALL NOT be moved to Shared.

#### Scenario: Client-only models stay in Blazor
- **WHEN** searching Shared for Blazor client-only types (`ApiException`, `ProblemDetails` binding helpers, `StockVersionResponse`)
- **THEN** they SHALL NOT exist there — they remain in `ArggonStores.Web/Models/`

#### Scenario: SearchRequest stays in API
- **WHEN** searching for `SearchRequest` in Shared
- **THEN** it SHALL NOT exist there — the API-only marketplace request types remain in the Application layer (`Application/Marketplace/SearchDtos.cs`)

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

All DTO types that now live in Shared SHALL be removed from `ArggonStores.Web/Models/`. Only the client-only types with no Shared counterpart SHALL remain there (`Common.cs`: `ApiException`, `ProblemDetails`, `StockVersionResponse`); types the API also returns (including `CartItem`) SHALL come from Shared.

#### Scenario: Duplicate DTOs removed from Models/
- **WHEN** listing files in `ArggonStores.Web/Models/`
- **THEN** only `Common.cs` (client-only types) SHALL remain
- **AND** no file named after a Shared DTO area (e.g., `Auth.cs`, `Product.cs`, `Sale.cs`, `Store.cs`, `Dashboard.cs`, `Inventory.cs`, `Cart.cs`) SHALL exist in `Models/`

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

- [ ] Shared class library exists at src/shared/ArggonStores.Shared/ — `ArggonStores.Shared.csproj` targets `net10.0` with zero `<PackageReference>` and builds clean
- [ ] DTOs use record types with Guid IDs — `ProductDto.Id` is `Guid`, `CreatedAt`/`UpdatedAt` are `DateTime`, `LoginResponse.User.Id` is `Guid`
- [ ] DTOs organized by domain area — `Account/`…`Store/` directories exist and contain the domain DTO files
- [ ] Blazor-specific and API-only types stay local — client-only types live in `Web/Models/`, `SearchRequest` lives in `Application/Marketplace/`; neither exists in Shared
- [ ] API consumer — API references Shared project — `ArggonStores.Application.csproj` contains the Shared `ProjectReference`
- [ ] API consumer — Duplicate DTOs removed from Application/DTOs/ — `Application/DTOs/` holds no type that duplicates Shared; the build resolves Shared types
- [ ] API consumer — Inverted API → Blazor reference removed — `ArggonStores.Api.csproj` references no Blazor project
- [ ] API consumer — Services in Application use Shared DTOs — `StoreService` signatures reference `ArggonStores.Shared.StoreDto`
- [ ] API consumer — API controllers use Shared DTOs — `AuthController.Login` binds `LoginRequest` from `ArggonStores.Shared`
- [ ] Blazor consumer — Blazor references Shared project — `ArggonStores.Web.csproj` contains the Shared `ProjectReference`
- [ ] Blazor consumer — Blazor Models/ duplicates are removed — `Models/` contains only `Common.cs`; no Shared-named DTO files remain
- [ ] Blazor consumer — Blazor uses Guid IDs consistently — `CartState`/`ProductSearch` use `Guid` product ids with Guid equality
- [ ] Blazor consumer — Blazor receives Shared types from API — `ApiClient` deserializes `ProductDto` (Guid `Id`) and serializes `LoginRequest` with a Guid user id

