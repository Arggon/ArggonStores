---
spec_id: repository-abstractions-090
title: Repository Abstractions
status: implemented
created: 2026-09-16
---

# Spec: Repository Abstractions (repository-abstractions-090)

## Purpose

Define repository and unit of work abstractions in the Domain layer to decouple persistence from business logic, enabling Clean Architecture compliance, unit testing, and persistence strategy flexibility.

## Synopsis

`Domain/Abstractions/` defines a generic `IRepository<T>` (GetById, GetAll, Add, Update, Remove, Exists — all CancellationToken-aware) plus per-entity repository interfaces that extend it with domain-specific queries, and `IUnitOfWork.SaveChangesAsync` for transaction coordination. Every interface has an EF Core implementation in `Infrastructure/Repositories/` registered as scoped services via Infrastructure extension methods; Application and Domain carry no EF Core references. Store inventory exposes atomic stock mutation operations (`TryDeductStockAtomicallyAsync`, `TryRestoreStockAtomicallyAsync`) that apply their effect in a single database statement and report success by rows affected — insufficient stock returns `false` rather than throwing. Repository query methods push filtering, aggregation, and pagination to SQL, replacing full-table `GetAllAsync()` loads in hot paths, and `StoreInventoryRepository.Update` merges onto a tracked twin while adopting the incoming `RowVersion` as the concurrency check value so a conflicting write surfaces as a concurrency exception on save instead of a silent overwrite.

## Acceptance criteria

### Requirement: Generic IRepository<T> interface
The system SHALL provide a generic `IRepository<T>` interface in `Domain/Abstractions/` defining standard persistence operations: GetById, GetAll, Add, Update, Remove, and Exists. All methods MUST support `CancellationToken`.

#### Scenario: IRepository provides standard CRUD operations
- **WHEN** a service needs to read or persist an entity
- **THEN** it SHALL use `IRepository<T>` methods: `GetByIdAsync`, `GetAllAsync`, `AddAsync`, `Update`, `Remove`, and `ExistsAsync`
- **AND** all methods SHALL accept an optional `CancellationToken` parameter

#### Scenario: IRepository returns null for missing entities
- **WHEN** `GetByIdAsync` is called with a non-existent id
- **THEN** it SHALL return `null`

### Requirement: Per-entity repository interfaces
Each aggregate root entity SHALL have a dedicated repository interface in `Domain/Abstractions/` that extends `IRepository<T>` with domain-specific query methods. The following repository interfaces SHALL exist: `IProductRepository`, `ISaleRepository`, `IOrderRepository`, `IStoreRepository`, `IUserRepository`, `IStoreInventoryRepository`, `ICategoryRepository`, `ICartRepository`, `IStoreProductRepository`, `IStoreProductPriceRepository`, `IStorefrontProductRepository`, `IStockMovementRepository`, `IPaymentTransactionRepository`.

#### Scenario: Repository interface extends IRepository
- **WHEN** inspecting `IProductRepository`
- **THEN** it SHALL extend `IRepository<Product>`
- **AND** it SHALL declare `GetByBarcodeAsync(string barcode, Guid? storeId)`, `GetCatalogAsync()`, and `SearchPaginatedAsync(string? search, int page, int pageSize, Guid? categoryId, bool includeInactive, Guid? storeId)`

#### Scenario: ISaleRepository provides sales-specific queries
- **WHEN** inspecting `ISaleRepository`
- **THEN** it SHALL extend `IRepository<Sale>`
- **AND** it SHALL declare `GetSalesPaginatedAsync`, `GetByExternalIdAsync`, `GetStatsAsync`, `GetByStorePaginatedAsync`, `GetWithItemsAsync`, and `GetReceiptSequenceAsync`

#### Scenario: IOrderRepository provides order-specific queries
- **WHEN** inspecting `IOrderRepository`
- **THEN** it SHALL extend `IRepository<EcommerceOrder>`
- **AND** it SHALL declare `GetByTokenAsync`, `GetOrdersPaginatedAsync`, `GetWithTransactionsAsync`, and `GetWithItemsAsync`

#### Scenario: IStoreRepository provides subdomain lookup
- **WHEN** inspecting `IStoreRepository`
- **THEN** it SHALL extend `IRepository<Store>`
- **AND** it SHALL declare `GetBySubdomainAsync(string subdomain)` and `ExistsAnyAsync()`

#### Scenario: IUserRepository provides authentication query
- **WHEN** inspecting `IUserRepository`
- **THEN** it SHALL extend `IRepository<User>`
- **AND** it SHALL declare `GetByUsernameAsync(string username)`

#### Scenario: IStoreInventoryRepository provides stock queries
- **WHEN** inspecting `IStoreInventoryRepository`
- **THEN** it SHALL extend `IRepository<StoreInventory>`
- **AND** it SHALL declare `GetByStoreAndProductAsync(Guid storeId, Guid productId)`, `GetLowStockAsync(Guid? storeId, int threshold)`, `GetByStoreProductIdsAsync`, and `GetAvailabilityAsync`

### Requirement: Atomic stock mutation operations on IStoreInventoryRepository
The store inventory repository interface SHALL expose atomic stock mutation operations as first-class members alongside its query methods: an atomic conditional deduction and an atomic restoration. Both SHALL perform their availability effect in a single database statement, refresh the inventory concurrency token, and report success by the number of affected rows rather than by throwing.

#### Scenario: Atomic conditional deduction is part of the interface
- **WHEN** inspecting `IStoreInventoryRepository`
- **THEN** it SHALL declare an operation that decrements a product's store stock only when the persisted stock covers the requested quantity, in a single database statement
- **AND** the operation SHALL return whether exactly one row was updated

#### Scenario: Atomic restoration is part of the interface
- **WHEN** inspecting `IStoreInventoryRepository`
- **THEN** it SHALL declare an operation that adds a quantity back to a product's store stock in a single database statement without requiring a previously read stock value
- **AND** both operations SHALL refresh the row's concurrency token so subsequent tracked writes detect the change

#### Scenario: Implementation executes against the database without loading the entity
- **WHEN** either atomic mutation operation is invoked
- **THEN** the implementation SHALL update the target row directly in the database without fetching the entity into memory

#### Scenario: Insufficient stock does not throw
- **WHEN** the atomic deduction is invoked for a quantity exceeding the persisted stock
- **THEN** the operation SHALL return `false` (zero rows updated) without throwing
- **AND** the stored stock SHALL remain unchanged, and the caller decides how to surface the failure

#### Scenario: ICategoryRepository provides hierarchical queries
- **WHEN** inspecting `ICategoryRepository`
- **THEN** it SHALL extend `IRepository<Category>`
- **AND** it SHALL declare `GetWithChildrenAsync()` and `GetAllWithParentNameAsync()`

#### Scenario: ICartRepository provides cart queries
- **WHEN** inspecting `ICartRepository`
- **THEN** it SHALL extend `IRepository<EcommerceCart>`
- **AND** it SHALL declare `GetWithItemsAsync(Guid id)`, `GetWithItemsTrackingAsync(Guid id)`, `GetByStoreIdAsync(Guid storeId)`, `RemoveItems(IEnumerable<EcommerceCartItem> items)`, and `AddItemsAsync(IEnumerable<EcommerceCartItem> items)`

#### Scenario: IStoreProductRepository provides store-product link queries
- **WHEN** inspecting `IStoreProductRepository`
- **THEN** it SHALL extend `IRepository<StoreProduct>`
- **AND** it SHALL declare `GetByStoreAndProductAsync`, `GetByStorePaginatedAsync`, `RemoveProductFromStoreAsync`, and `ExistsAsync`

#### Scenario: IStoreProductPriceRepository provides price queries
- **WHEN** inspecting `IStoreProductPriceRepository`
- **THEN** it SHALL extend `IRepository<StoreProductPrice>`
- **AND** it SHALL declare `GetByStoreAndProductAsync`, `GetPriceHistoryAsync`, and `GetPricesForProductsAsync`

#### Scenario: IStorefrontProductRepository provides public product queries
- **WHEN** inspecting `IStorefrontProductRepository`
- **THEN** it SHALL extend `IRepository<Product>`
- **AND** it SHALL declare `GetActiveWithStockAsync(Guid? storeId, int page, int pageSize)` and `GetByIdWithStockAsync(Guid id, Guid? storeId)`

#### Scenario: IStockMovementRepository provides audit queries
- **WHEN** inspecting `IStockMovementRepository`
- **THEN** it SHALL extend `IRepository<StockMovement>`
- **AND** it SHALL declare `GetRecentForStoreAsync(Guid storeId, int count)`

#### Scenario: IPaymentTransactionRepository provides payment queries
- **WHEN** inspecting `IPaymentTransactionRepository`
- **THEN** it SHALL extend `IRepository<PaymentTransaction>`
- **AND** it SHALL declare `GetByOrderIdAsync(Guid orderId)`

### Requirement: IUnitOfWork for transaction coordination
The system SHALL provide an `IUnitOfWork` interface in `Domain/Abstractions/` with a `SaveChangesAsync(CancellationToken)` method that commits all pending changes within a single database transaction.

#### Scenario: Services use IUnitOfWork instead of DbContext.SaveChangesAsync
- **WHEN** a service method completes its data mutations
- **THEN** it SHALL call `_unitOfWork.SaveChangesAsync()` instead of `_context.SaveChangesAsync()`

#### Scenario: Existing transaction logic is preserved
- **WHEN** a service method manually begins a database transaction
- **THEN** the manual transaction SHALL wrap the `IUnitOfWork.SaveChangesAsync()` call
- **AND** the transaction commit/rollback behavior SHALL remain identical to current behavior

### Requirement: IStoreProductPriceResolver moved to Domain/Abstractions
The `IStoreProductPriceResolver` interface SHALL be relocated from `Application/Services/` to `Domain/Abstractions/`. Its method signature SHALL remain identical.

#### Scenario: Interface contract is preserved
- **WHEN** any existing consumer references `IStoreProductPriceResolver`
- **THEN** it SHALL continue to compile after the move with only a `using` statement change

### Requirement: Repository implementations in Infrastructure/Repositories
All repository interfaces SHALL have concrete implementations in `Infrastructure/Repositories/` using EF Core `PosDbContext`. The generic `Repository<T>` base class SHALL implement `IRepository<T>` with standard EF Core operations. Per-entity repositories MAY override `Update` to implement merge-on-twin behavior when the entity uses batch deduction patterns.

#### Scenario: Generic Repository<T> delegates to DbSet
- **WHEN** `Repository<T>.GetByIdAsync(id)` is called
- **THEN** it SHALL call `_context.Set<T>().FindAsync(id)`

#### Scenario: Specific repository adds EF queries
- **WHEN** `ProductRepository.GetByBarcodeAsync(barcode, storeId)` is called
- **THEN** it SHALL query `_context.Products` with LINQ and include store-specific price/stock resolution

#### Scenario: StoreInventoryRepository.Update merges onto tracked twin
- **WHEN** `StoreInventoryRepository.Update(entity)` is called with an entity whose `Id` matches a different tracked instance in the DbContext's local change tracker
- **THEN** the override SHALL copy `Stock` and `MinStock` onto the tracked instance via `SetStock`
- **AND** it SHALL adopt the incoming entity's `RowVersion` as the concurrency check value for the subsequent save, so the optimistic-concurrency WHERE clause reflects the most recent read rather than the tracked twin's older token
- **AND** it SHALL mark the tracked instance as `EntityState.Modified`

#### Scenario: StoreInventoryRepository.Update delegates to base when same reference
- **WHEN** `StoreInventoryRepository.Update(entity)` is called with the exact same instance already tracked
- **THEN** the override SHALL delegate to `Repository<StoreInventory>.Update` (base behavior)

#### Scenario: StoreInventoryRepository.Update delegates to base when no twin
- **WHEN** `StoreInventoryRepository.Update(entity)` is called and no `StoreInventory` with the same `Id` exists in the local change tracker
- **THEN** the override SHALL delegate to `Repository<StoreInventory>.Update` (base behavior)

#### Scenario: Conflicting concurrent write fails loudly
- **WHEN** `SaveChangesAsync` saves a `StoreInventory` whose `RowVersion` was adopted from the incoming entity and another writer has changed the row in the meantime
- **THEN** the concurrency check SHALL cause the save to throw a concurrency exception rather than silently overwriting the other writer's stock change

### Requirement: DI registration in Infrastructure Extensions
All repository interfaces and their implementations SHALL be registered via `IServiceCollection` extension methods in `Infrastructure/Extensions/`. The existing `ServiceCollectionExtensions.cs` SHALL be updated to register repositories, and a new `AddRepositories()` method SHALL be added.

#### Scenario: Repositories are registered as scoped services
- **WHEN** the DI container is built
- **THEN** all `IRepository<T>` and per-entity repository implementations SHALL be registered as scoped services

### Requirement: No Entity Framework references in Application or Domain
After this change, `ArggonStores.Application.csproj` SHALL NOT reference `Microsoft.EntityFrameworkCore` or any EF Core packages. `ArggonStores.Domain.csproj` SHALL remain package-free.

#### Scenario: Application project has no EF Core package
- **WHEN** inspecting `ArggonStores.Application.csproj`
- **THEN** it SHALL NOT contain any `Microsoft.EntityFrameworkCore` package references
- **AND** it SHALL NOT reference `ArggonStores.Infrastructure`

#### Scenario: Domain project has zero package references
- **WHEN** inspecting `ArggonStores.Domain.csproj`
- **THEN** it SHALL contain zero `<PackageReference>` and zero `<ProjectReference>` elements

### Requirement: InMemory DB check removed from production code
The pattern `_context.Database.ProviderName != "Microsoft.EntityFrameworkCore.InMemory"` SHALL be removed from all production service files. Transaction management SHALL use `IUnitOfWork` consistently regardless of database provider.

#### Scenario: No provider checks in production code
- **WHEN** searching for `ProviderName` or `InMemory` in `src/api/ArggonStores.Application/`
- **THEN** no matches SHALL be found

### Requirement: Repository query methods push aggregation and pagination to SQL
Per-entity repository interfaces SHALL expose purpose-built query methods that push filtering, aggregation (SUM/AVG/COUNT/GROUP BY), ordering, and pagination to the database. These methods SHALL replace full-table `GetAllAsync()` loads in aggregation and list hot paths.

#### Scenario: Dashboard statistics aggregated in SQL
- **WHEN** a dashboard statistics request is made
- **THEN** the repository SHALL execute the SUM/AVG/COUNT/GROUP BY aggregations in a single database query
- **AND** SHALL NOT load full `Sale`, `SaleItem`, `StoreInventory`, or `StockMovement` tables into memory to compute the statistics

#### Scenario: Marketplace search paginated in SQL
- **WHEN** a marketplace search is made with `page`/`pageSize`
- **THEN** the repository SHALL apply the product, stock, and active-store filters, ordering, and paging in the database
- **AND** SHALL return only the requested page with an accurate total count

#### Scenario: Catalog paginated in SQL
- **WHEN** the global catalog is requested with `page`/`pageSize`
- **THEN** the repository SHALL page the active products in the database
- **AND** SHALL return only the requested page

### Requirement: Existing full-table loads removed from hot paths
Services that currently materialize large tables with `GetAllAsync()` and aggregate or page with LINQ-to-Objects SHALL use the new query methods instead.

#### Scenario: No full-table load for large aggregations
- **WHEN** a service computes a dashboard statistic or paginated list
- **THEN** the implementation SHALL call the repository query method rather than `GetAllAsync()` followed by LINQ-to-Objects

### Verification checklist

- [ ] Generic IRepository<T> interface — `Domain/Abstractions/IRepository.cs` declares GetById/GetAll/Add/Update/Remove/Exists with `CancellationToken`; a missing id returns `null`
- [ ] Per-entity repository interfaces — every interface named in the requirement exists in `Domain/Abstractions/` and extends `IRepository<T>` with the listed query methods
- [ ] Atomic stock mutation operations on IStoreInventoryRepository — `TryDeductStockAtomicallyAsync`/`TryRestoreStockAtomicallyAsync` return `bool`; deduction beyond stock returns `false` without throwing and leaves stock unchanged
- [ ] IUnitOfWork for transaction coordination — services call `IUnitOfWork.SaveChangesAsync`; manual transactions still wrap the call
- [ ] IStoreProductPriceResolver moved to Domain/Abstractions — the interface lives in `Domain/Abstractions/` with its original signature
- [ ] Repository implementations in Infrastructure/Repositories — `Repository<T>` delegates to `DbSet`; `StoreInventoryRepository.Update` merges onto a tracked twin, adopts the incoming `RowVersion`, and a conflicting save throws a concurrency exception
- [ ] DI registration in Infrastructure Extensions — repositories registered as scoped via Infrastructure extension methods
- [ ] No Entity Framework references in Application or Domain — `ArggonStores.Application.csproj` has no EF Core packages; `ArggonStores.Domain.csproj` has zero package/project references
- [ ] InMemory DB check removed from production code — `grep -r "ProviderName\|InMemory" src/api/ArggonStores.Application/` returns nothing
- [ ] Repository query methods push aggregation and pagination to SQL — dashboard statistics aggregate in one SQL query; marketplace search and catalog return only the requested page
- [ ] Existing full-table loads removed from hot paths — no dashboard/pagination hot path calls `GetAllAsync()` followed by LINQ-to-Objects aggregation

