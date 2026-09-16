---
spec_id: shared-dto-package-101
title: Shared DTO Package
status: implemented
created: 2026-09-16
---

# Spec: Shared DTO Package (shared-dto-package-101)

## Purpose

Create a shared class library project (`ArggonStores.Shared`) containing canonical DTO definitions used by both the API and Blazor projects, eliminating type duplication across the solution.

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

### Verification checklist

- [ ] Shared class library exists at src/shared/ArggonStores.Shared/ — scenarios below stay green
- [ ] DTOs use record types with Guid IDs — scenarios below stay green
- [ ] DTOs organized by domain area — scenarios below stay green
- [ ] Blazor-specific and API-only types stay local — scenarios below stay green

