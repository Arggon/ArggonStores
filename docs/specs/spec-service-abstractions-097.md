---
spec_id: service-abstractions-097
title: Service Abstractions
status: implemented
created: 2026-09-16
---

# Spec: Service Abstractions (service-abstractions-097)

## Purpose

Define service interface contracts in the Application layer to enable dependency inversion — controllers depend on abstractions rather than concrete implementations, supporting unit testing through mocking and decoupling HTTP concerns from business logic.

## Synopsis

Every Application service (`SaleService`, `ProductService`, `OrderService`, `CategoryService`, `CartService`, `StoreService`, `StoreProductService`, `StoreInventoryService`, `StoreProductPriceService`, `StorefrontProductService`, `MarketplaceSearchService`, `DashboardService`, `PaymentService`, `AuthService`) has an interface in `Application/Abstractions/` that controllers inject instead of concrete classes, with DI mapping each interface to a scoped implementation. `AuthService` lives in the Application layer (`Application/Auth/`) and no controller injects `PosDbContext` directly. Service interfaces declare `CancellationToken` on every async method (propagated to repository and I/O calls), and list-returning methods accept `page`/`pageSize` and return `PaginatedResponse<T>`. An authentication failure surfaces as a `null` result from the service and an HTTP 401 from the controller, not an exception.

## Acceptance criteria

### Requirement: Service interfaces in Application/Abstractions
Each concrete Application Service SHALL have a corresponding interface in `Application/Abstractions/` defining its public contract. The following interfaces SHALL exist: `ISaleService`, `IProductService`, `IOrderService`, `ICategoryService`, `ICartService`, `IStoreService`, `IStoreProductService`, `IStoreInventoryService`, `IStoreProductPriceService`, `IStorefrontProductService`, `IMarketplaceSearchService`, `IDashboardService`, `IPaymentService`, `IAuthService`.

#### Scenario: Each service has a matching interface
- **WHEN** inspecting `Application/Abstractions/`
- **THEN** each interface SHALL declare the same public method signatures as its corresponding concrete service
- **AND** each concrete service SHALL implement its interface

### Requirement: Controllers inject service interfaces instead of concrete classes
All API controllers SHALL inject service interfaces rather than concrete service classes. The DI container SHALL map each interface to its concrete implementation.

#### Scenario: Controller constructor uses interfaces
- **WHEN** inspecting any controller's constructor parameters
- **THEN** each service parameter SHALL be declared as the interface type (`ISaleService`, `IProductService`, etc.) and NOT as the concrete class

#### Scenario: DI registration maps interface to implementation
- **WHEN** inspecting `Program.cs` or DI extension methods
- **THEN** each interface SHALL be registered with its concrete implementation as a scoped service: `services.AddScoped<ISaleService, SaleService>()`

### Requirement: AuthService moved to Application layer
The `AuthService` SHALL be relocated from `Api/Services/` to the Application layer and SHALL implement `IAuthService` defined in `Application/Abstractions/`.

#### Scenario: AuthService lives in Application
- **WHEN** building the project
- **THEN** `AuthService` SHALL be located in the `ArggonStores.Application` assembly (`Application/Auth/AuthService.cs`)
- **AND** `Api/Services/AuthService.cs` SHALL no longer exist

#### Scenario: Invalid credentials are not an exception
- **WHEN** a login is attempted with an unknown username, an inactive user, or a wrong password
- **THEN** `AuthService` SHALL return `null` rather than throwing
- **AND** the controller SHALL respond with HTTP 401 Unauthorized

### Requirement: No PosDbContext in any controller
After this change, no API controller SHALL inject `PosDbContext` directly. All data access SHALL be through service and repository interfaces.

#### Scenario: Controllers have no DbContext dependency
- **WHEN** inspecting all controller constructors in `ArggonStores.Api.Controllers`
- **THEN** none SHALL include `PosDbContext` as a constructor parameter

### Requirement: Service methods accept CancellationToken
Every async method declared on an Application service interface SHALL accept a `CancellationToken` parameter (defaulting to `CancellationToken.None`) and the concrete implementation SHALL propagate it to the repository and I/O calls it makes.

#### Scenario: Service interface declares CancellationToken
- **WHEN** inspecting an Application service interface
- **THEN** each async method SHALL declare a `CancellationToken` parameter
- **AND** the concrete service SHALL pass it to every awaited repository or I/O operation

### Requirement: Service methods accept pagination parameters
Every service method that returns a list SHALL accept `page` and `pageSize` parameters and SHALL return a `PaginatedResponse<T>`.

#### Scenario: List service returns a page
- **WHEN** a service list method is called with `page` and `pageSize`
- **THEN** it SHALL return a `PaginatedResponse<T>` containing the requested page and the total count

### Verification checklist

- [ ] Service interfaces in Application/Abstractions — every interface listed in the requirement exists in `Application/Abstractions/` and is implemented by its concrete service
- [ ] Controllers inject service interfaces instead of concrete classes — no controller constructor parameter names a concrete `*Service` class; DI registrations map interface → scoped implementation
- [ ] AuthService moved to Application layer — `src/api/ArggonStores.Application/Auth/AuthService.cs` exists; `Api/Services/AuthService.cs` does not; bad credentials return HTTP 401 without an exception
- [ ] No PosDbContext in any controller — no controller in `ArggonStores.Api.Controllers` has a `PosDbContext` constructor parameter
- [ ] Service methods accept CancellationToken — every async method on the interfaces declares a `CancellationToken` and the implementations propagate it
- [ ] Service methods accept pagination parameters — list methods take `page`/`pageSize` and return `PaginatedResponse<T>`

