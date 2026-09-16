---
spec_id: blazor-store-service-split-018
title: Blazor Store Service Split
status: implemented
created: 2026-09-16
---

# Spec: Blazor Store Service Split (blazor-store-service-split-018)

## Purpose

Define the new focused Blazor service interfaces that replace the monolithic `IStoreService`, enabling ISP compliance by ensuring each component depends only on the methods it uses. Scope: the store service family on the Blazor client — store CRUD, store-product association, inventory, per-store pricing, and public marketplace queries. The interface inventory that lists these five interfaces is owned by `blazor-service-interfaces-015`; the shared cache coordination they use is owned by `blazor-store-cache-extraction-017`.

## Synopsis

The Blazor client SHALL expose five focused store interfaces in `Services/Abstractions/` — `IStoreCrudService` (7 methods), `IStoreProductClientService` (4), `IStoreInventoryClientService` (2), `IStorePricingClientService` (2), `IMarketplaceClientService` (4) — each with a concrete implementation and each declaring only its own operation group. The monolithic `IStoreService`/`StoreService` pair SHALL be deleted, and DI SHALL register the five focused interface/implementation pairs with no `IStoreService` registration remaining. Components SHALL inject only the focused interface(s) they use, so no component sees another capability's methods. WHEN any source file still references `IStoreService` after removal, the project SHALL fail to compile, guaranteeing the split is total. Runtime failures of the underlying API calls SHALL surface through each implementation's existing error handling, unchanged by the split.

## Acceptance criteria

### Requirement: IStoreCrudService interface exists
A new `IStoreCrudService` interface SHALL exist in `Services/Abstractions/` declaring store CRUD operations: `GetStoresAsync`, `GetStoreAsync`, `GetStoreBySubdomainAsync`, `CreateStoreAsync`, `RegisterStoreAsync`, `UpdateStoreAsync`, `DeleteStoreAsync`. A corresponding `StoreCrudService` class SHALL implement it.

#### Scenario: IStoreCrudService declares CRUD methods
- **WHEN** inspecting `Services/Abstractions/IStoreCrudService.cs`
- **THEN** it SHALL declare 7 methods matching the signatures of the original store CRUD methods from `IStoreService`
- **AND** `StoreCrudService` SHALL implement `IStoreCrudService`

#### Scenario: IStoreCrudService does not declare product or inventory methods
- **WHEN** inspecting `Services/Abstractions/IStoreCrudService.cs`
- **THEN** it SHALL NOT declare any methods related to products, inventory, pricing, or marketplace

### Requirement: IStoreProductClientService interface exists
A new `IStoreProductClientService` interface SHALL exist in `Services/Abstractions/` declaring store-product association operations: `GetStoreProductsAsync`, `AddStoreProductAsync`, `AddStoreProductsAsync`, `RemoveStoreProductAsync`. A corresponding `StoreProductClientService` class SHALL implement it.

#### Scenario: IStoreProductClientService declares product association methods
- **WHEN** inspecting `Services/Abstractions/IStoreProductClientService.cs`
- **THEN** it SHALL declare 4 methods for store-product association
- **AND** `StoreProductClientService` SHALL implement `IStoreProductClientService`

#### Scenario: IStoreProductClientService does not declare inventory or pricing methods
- **WHEN** inspecting `Services/Abstractions/IStoreProductClientService.cs`
- **THEN** it SHALL NOT declare any methods related to inventory, pricing, or marketplace

### Requirement: IStoreInventoryClientService interface exists
A new `IStoreInventoryClientService` interface SHALL exist in `Services/Abstractions/` declaring inventory operations: `GetStoreInventoryAsync`, `UpdateInventoryAsync`. A corresponding `StoreInventoryClientService` class SHALL implement it.

#### Scenario: IStoreInventoryClientService declares inventory methods
- **WHEN** inspecting `Services/Abstractions/IStoreInventoryClientService.cs`
- **THEN** it SHALL declare 2 methods for inventory management
- **AND** `StoreInventoryClientService` SHALL implement `IStoreInventoryClientService`

#### Scenario: IStoreInventoryClientService does not declare CRUD or marketplace methods
- **WHEN** inspecting `Services/Abstractions/IStoreInventoryClientService.cs`
- **THEN** it SHALL NOT declare any methods related to store CRUD, products, pricing, or marketplace

### Requirement: IStorePricingClientService interface exists
A new `IStorePricingClientService` interface SHALL exist in `Services/Abstractions/` declaring pricing operations: `UpdateStoreProductPriceAsync`, `GetPriceHistoryAsync`. A corresponding `StorePricingClientService` class SHALL implement it.

#### Scenario: IStorePricingClientService declares pricing methods
- **WHEN** inspecting `Services/Abstractions/IStorePricingClientService.cs`
- **THEN** it SHALL declare 2 methods for per-store pricing
- **AND** `StorePricingClientService` SHALL implement `IStorePricingClientService`

#### Scenario: IStorePricingClientService does not declare inventory or CRUD methods
- **WHEN** inspecting `Services/Abstractions/IStorePricingClientService.cs`
- **THEN** it SHALL NOT declare any methods related to inventory, store CRUD, or marketplace

### Requirement: IMarketplaceClientService interface exists
A new `IMarketplaceClientService` interface SHALL exist in `Services/Abstractions/` declaring public marketplace operations: `GetPublicStoresAsync`, `GetPublicStoreAsync`, `SearchMarketplaceAsync`, `GetProductStoresAsync`. A corresponding `MarketplaceClientService` class SHALL implement it.

#### Scenario: IMarketplaceClientService declares marketplace methods
- **WHEN** inspecting `Services/Abstractions/IMarketplaceClientService.cs`
- **THEN** it SHALL declare 4 methods for public marketplace queries
- **AND** `MarketplaceClientService` SHALL implement `IMarketplaceClientService`

#### Scenario: IMarketplaceClientService does not declare CRUD or inventory methods
- **WHEN** inspecting `Services/Abstractions/IMarketplaceClientService.cs`
- **THEN** it SHALL NOT declare any methods related to store CRUD, products, inventory, or pricing

### Requirement: Old IStoreService interface removed
The existing `IStoreService` interface and its `StoreService` implementation SHALL be removed from `Services/Abstractions/` and `Services/` respectively. No file named `IStoreService.cs` or `StoreService.cs` SHALL exist in the Blazor services directory after this change.

#### Scenario: Old IStoreService no longer exists
- **WHEN** inspecting `Services/Abstractions/`
- **THEN** there SHALL be no file named `IStoreService.cs`
- **AND** there SHALL be no file named `StoreService.cs` in `Services/`

#### Scenario: Stale IStoreService reference fails compilation
- **WHEN** any `.cs` or `.razor` file still references `IStoreService` or injects `StoreService`
- **THEN** the Blazor project SHALL fail to compile (type or namespace not found)
- **AND** no component SHALL silently fall back to a concrete-only injection

### Requirement: DI registration maps new interfaces
`Program.cs` SHALL register each new service interface to its concrete implementation using `services.AddScoped<IInterface, Concrete>()`. The old `AddScoped<IStoreService, StoreService>()` registration SHALL be removed.

#### Scenario: All new interfaces registered in DI
- **WHEN** inspecting `Program.cs`
- **THEN** it SHALL register `IStoreCrudService`, `IStoreProductClientService`, `IStoreInventoryClientService`, `IStorePricingClientService`, and `IMarketplaceClientService`
- **AND** it SHALL NOT contain a registration for `IStoreService`

### Verification checklist

- [ ] IStoreCrudService interface exists — scenarios below stay green
- [ ] IStoreProductClientService interface exists — scenarios below stay green
- [ ] IStoreInventoryClientService interface exists — scenarios below stay green
- [ ] IStorePricingClientService interface exists — scenarios below stay green
- [ ] IMarketplaceClientService interface exists — scenarios below stay green
- [ ] Old IStoreService interface removed — scenarios below stay green
- [ ] DI registration maps new interfaces — scenarios below stay green

