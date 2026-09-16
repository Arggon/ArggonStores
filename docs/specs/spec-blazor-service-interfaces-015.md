---
spec_id: blazor-service-interfaces-015
title: Blazor Service Interfaces
status: implemented
created: 2026-09-16
---

# Spec: Blazor Service Interfaces (blazor-service-interfaces-015)

## Purpose

Define service interface contracts in the Blazor Services layer to enable dependency inversion — Blazor components and layouts depend on abstractions rather than concrete implementations, supporting unit testing through mocking and decoupling service consumption from implementation details. Scope: every injectable service class under `Services/`; static utilities (`LocalStorage`, `QueryKeys`) are out of scope. Invariant: the public contract of a service lives on its interface, never on the concrete class.

## Synopsis

Every injectable Blazor service SHALL expose its public contract through an interface in `Services/Abstractions/`, and components, layouts, and fellow services SHALL depend only on those abstractions. Dependency injection SHALL map each interface to exactly one concrete implementation via `AddScoped<IInterface, Concrete>()`; static utility classes SHALL have no interface and SHALL NOT appear in DI registrations. The former monolithic `IStoreService` SHALL be replaced by the five focused store interfaces owned by `blazor-store-service-split-018`. A concrete service whose implementation drifts from its declared interface SHALL fail compilation, so contract drift cannot ship. Failure of a service's remote call is surfaced by the service's own error handling, not by the interface layer; interface members declare the async signatures callers await.

## Acceptance criteria

### Requirement: Service interfaces in Services/Abstractions
Each Blazor service SHALL have a corresponding interface in `Services/Abstractions/` defining its public contract. Static utility classes (`LocalStorage`, `QueryKeys`) SHALL NOT require interfaces. The following interfaces SHALL exist: `IApiClient`, `IAuthState`, `IBarcodeScanService`, `IBroadcastChannelService`, `ICartState`, `ICashShiftService`, `IDashboardService`, `IKeyboardShortcutService`, `IOrderService`, `IPaymentPreferenceService`, `IProductService`, `ICategoryService`, `IQueryCacheService`, `ISaleService`, `IStorefrontService`, `IStoreCrudService`, `IStoreProductClientService`, `IStoreInventoryClientService`, `IStorePricingClientService`, `IMarketplaceClientService`, `IStoreSettingsService`.

#### Scenario: Each service has a matching interface
- **WHEN** inspecting `Services/Abstractions/`
- **THEN** each interface SHALL declare the same public method signatures as its corresponding concrete service
- **AND** each concrete service class SHALL implement its interface (`: IInterface`)

#### Scenario: Static classes do not get interfaces
- **WHEN** inspecting `Services/Abstractions/`
- **THEN** there SHALL be no `ILocalStorage` or `IQueryKeys` interfaces
- **AND** `LocalStorage` and `QueryKeys` SHALL remain static classes unchanged

#### Scenario: ApiClient interface includes HTTP methods
- **WHEN** inspecting `IApiClient`
- **THEN** it SHALL declare `GetAsync<T>`, `PostAsync<T>`, `PutAsync<T>`, `DeleteAsync`, `PublicGetAsync<T>`, `PublicPostAsync<T>`, `PublicDeleteAsync`, `PublicGetWithHeadersAsync<T>`, and `PublicPostWithHeadersAsync<T>`
- **AND** `ApiClient` SHALL implement `IApiClient`

#### Scenario: AuthState interface includes auth operations
- **WHEN** inspecting `IAuthState`
- **THEN** it SHALL declare `InitializeAsync`, `LoginWithResponseAsync`, `Logout`, `ScheduleRefresh`, `CancelRefresh`, `PersistRefreshTokenAsync`, `GetRefreshDelay`, `Dispose`, and `DisposeAsync`
- **AND** it SHALL declare properties `User`, `AccessToken`, `RefreshToken`, `StoreId`, and `IsAuthenticated`, `IsManager`
- **AND** it SHALL declare events `OnChange` and `OnRefreshNeeded`
- **AND** `AuthState` SHALL implement `IAuthState`

#### Scenario: CartState interface includes cart operations
- **WHEN** inspecting `ICartState`
- **THEN** it SHALL declare `InitializeAsync`, `AddItem`, `SelectNext`, `SelectPrevious`, `RemoveSelected`, `RemoveItem`, `UpdateQuantity`, `ClearCart`, `GetSubTotal`, `GetTaxTotal`, `GetTotal`
- **AND** it SHALL declare property `Items` and `SelectedIndex`
- **AND** it SHALL declare event `OnChange`
- **AND** `CartState` SHALL implement `ICartState`

#### Scenario: QueryCacheService interface includes cache operations
- **WHEN** inspecting `IQueryCacheService`
- **THEN** it SHALL declare `GetOrFetchAsync<T>`, `FetchAndCacheAsync<T>`, `InvalidateAndFetchAsync<T>`, `InvalidateByPrefix`, `Remove`, `IsCached`
- **AND** `QueryCacheService` SHALL implement `IQueryCacheService`

#### Scenario: BarcodeScanService interface includes lifecycle methods
- **WHEN** inspecting `IBarcodeScanService`
- **THEN** it SHALL declare `StartListeningAsync`, `StopListeningAsync`, and `DisposeAsync`
- **AND** it SHALL declare events `BarcodeScanned` and `ScanSucceeded`
- **AND** `BarcodeScanService` SHALL implement `IBarcodeScanService`

#### Scenario: BroadcastChannelService interface includes messaging
- **WHEN** inspecting `IBroadcastChannelService`
- **THEN** it SHALL declare `InitializeAsync`, `PostMessageAsync`, and `DisposeAsync`
- **AND** it SHALL declare event `OnMessage`
- **AND** `BroadcastChannelService` SHALL implement `IBroadcastChannelService`

#### Scenario: KeyboardShortcutService interface includes lifecycle and events
- **WHEN** inspecting `IKeyboardShortcutService`
- **THEN** it SHALL declare `StartListeningAsync`, `StopListeningAsync`, and `DisposeAsync`
- **AND** it SHALL declare events `CtrlK`, `CtrlP`, `CtrlL`, `CtrlNumber`, `ArrowUp`, `ArrowDown`, `Delete`, `Escape`
- **AND** `KeyboardShortcutService` SHALL implement `IKeyboardShortcutService`

#### Scenario: CashShiftService interface includes cash shift operations
- **WHEN** inspecting `ICashShiftService`
- **THEN** it SHALL declare `GetCurrentShiftAsync`, `StartShiftAsync`, `EndShiftAsync`, `PayInAsync`, `PayOutAsync`, `GetShiftsAsync`, `GetShiftReportAsync`, `GetPendingReconciliationAsync`, `ApproveAsync`, and `AdjustAsync`
- **AND** `CashShiftService` SHALL implement `ICashShiftService`

#### Scenario: Domain service interfaces include data methods
- **WHEN** inspecting `IDashboardService`, `IProductService`, `ICategoryService`, `IOrderService`, `IPaymentPreferenceService`, `ISaleService`, `IStorefrontService`, `IStoreCrudService`, `IStoreProductClientService`, `IStoreInventoryClientService`, `IStorePricingClientService`, and `IMarketplaceClientService`
- **THEN** each SHALL declare the same public async method signatures as its concrete counterpart
- **AND** each concrete service SHALL implement its respective interface

#### Scenario: IStoreService no longer listed
- **WHEN** inspecting `Services/Abstractions/`
- **THEN** there SHALL be no `IStoreService.cs` file
- **AND** the interface list SHALL include the 5 new store service interfaces instead

#### Scenario: StoreSettingsService interface includes store settings operations
- **WHEN** inspecting `IStoreSettingsService`
- **THEN** it SHALL declare `GetSettingsAsync`, `UpdateSettingsAsync`, and `GetMercadoPagoAuthorizationUrlAsync`
- **AND** `StoreSettingsService` SHALL implement `IStoreSettingsService`

### Requirement: DI registration maps interfaces to implementations
`Program.cs` SHALL register each service interface to its concrete implementation using `services.AddScoped<IInterface, Concrete>()`.

#### Scenario: All interfaces registered in DI
- **WHEN** inspecting `Program.cs`
- **THEN** each service interface SHALL be registered with its concrete implementation: `services.AddScoped<IApiClient, ApiClient>()`, `services.AddScoped<IAuthState, AuthState>()`, etc.
- **AND** `ICashShiftService` SHALL be registered as `AddScoped<ICashShiftService, CashShiftService>()` and `IStoreSettingsService` as `AddScoped<IStoreSettingsService, StoreSettingsService>()`
- **AND** no concrete-only registrations (`AddScoped<CashShiftService>()`, `AddScoped<StoreSettingsService>()`) SHALL remain
- **AND** static classes `LocalStorage` and `QueryKeys` SHALL NOT appear in DI registration

#### Scenario: HttpClient registration unchanged
- **WHEN** inspecting `Program.cs`
- **THEN** the `HttpClient` factory registration SHALL remain unchanged

#### Scenario: Implementation drift fails at compile time
- **WHEN** a concrete service class is edited so it no longer implements all members of its declared interface
- **THEN** the Blazor project SHALL fail to compile (CS0535 "does not implement interface member")
- **AND** the application SHALL NOT start with a partially implemented service contract

### Requirement: Components and layouts inject interfaces
All `.razor` files that currently inject concrete service classes SHALL inject the corresponding interfaces instead. Components that previously injected `IStoreService` SHALL inject only the specific interface(s) they need.

#### Scenario: Layouts use interface injection
- **WHEN** inspecting `Layouts/PosLayout.razor`
- **THEN** `@inject` directives SHALL use `IAuthState`, `IBarcodeScanService`, `IKeyboardShortcutService`, `ICartState`, and `IProductService`
- **WHEN** inspecting `Layouts/ManagerLayout.razor`
- **THEN** `@inject` directives SHALL use `IAuthState`, `IBarcodeScanService`, and `IStoreCrudService` (replacing `IStoreService`)

#### Scenario: Pages use interface injection
- **WHEN** inspecting the `@inject` directives in all `Pages/*.razor` files
- **THEN** each SHALL use the interface type instead of the concrete type for all service injections

#### Scenario: Pages use focused store service injection
- **WHEN** inspecting `Pages/Inventory.razor`
- **THEN** `@inject` directives SHALL use `IStoreInventoryClientService` instead of `IStoreService`
- **WHEN** inspecting `Pages/Marketplace/Homepage.razor`
- **THEN** `@inject` directives SHALL use `IMarketplaceClientService` instead of `IStoreService`
- **WHEN** inspecting `Pages/Marketplace/StoreSearch.razor`
- **THEN** `@inject` directives SHALL use `IMarketplaceClientService` instead of `IStoreService`
- **WHEN** inspecting `Pages/Marketplace/StoreDetail.razor`
- **THEN** `@inject` directives SHALL use `IMarketplaceClientService` instead of `IStoreService`
- **WHEN** inspecting `Pages/Marketplace/CreateStore.razor`
- **THEN** `@inject` directives SHALL use `IStoreCrudService` and `IMarketplaceClientService` instead of `IStoreService`
- **WHEN** inspecting `Pages/Storefront.razor.cs`
- **THEN** `@inject` directives SHALL use `IMarketplaceClientService` instead of `IStoreService`

#### Scenario: Components use interface injection
- **WHEN** inspecting the `@inject` directives in all `Components/*.razor` files
- **THEN** each SHALL use the interface type instead of the concrete type for all service injections

#### Scenario: Components use focused store service injection
- **WHEN** inspecting `Components/InventoryStockModal.razor.cs`
- **THEN** `@inject` directives SHALL use `IStoreInventoryClientService` instead of `IStoreService`
- **WHEN** inspecting `Components/InventoryPriceModal.razor.cs`
- **THEN** `@inject` directives SHALL use `IStorePricingClientService` instead of `IStoreService`
- **WHEN** inspecting `Components/ProductPicker.razor`
- **THEN** `@inject` directives SHALL use `IStoreProductClientService` instead of `IStoreService`
- **WHEN** inspecting `Components/ProductFormModal.razor`
- **THEN** `@inject` directives SHALL use `IStoreProductClientService` instead of `IStoreService`
- **WHEN** inspecting `Components/Receipt.razor`
- **THEN** `@inject` directives SHALL use `IStoreCrudService` instead of `IStoreService`

#### Scenario: Dead StorefrontCatalog injection removed
- **WHEN** inspecting `Components/Storefront/StorefrontCatalog.razor.cs`
- **THEN** there SHALL be no `IStoreService` injection
- **AND** the component SHALL compile and function correctly without it

#### Scenario: Cash shift pages and components inject ICashShiftService
- **WHEN** inspecting `Pages/CashShifts.razor`, `Pages/CashReconciliation.razor`, `Components/OpenShiftModal.razor`, `Components/CloseShiftScreen.razor`, `Components/CashMovementModal.razor`, `Components/AdjustShiftModal.razor`
- **THEN** the injection SHALL be typed as `ICashShiftService` instead of `CashShiftService`
- **WHEN** inspecting `Pages/Checkout.razor.cs`
- **THEN** the `[Inject]` property SHALL be typed as `ICashShiftService`

#### Scenario: StoreSettings page injects IStoreSettingsService
- **WHEN** inspecting `Pages/StoreSettings.razor.cs`
- **THEN** the `[Inject]` property SHALL be typed as `IStoreSettingsService` instead of `StoreSettingsService`

### Requirement: Services depend on interfaces instead of concrete classes
Service constructors SHALL accept interface types for their service dependencies instead of concrete class types.

#### Scenario: ApiClient depends on IAuthState
- **WHEN** inspecting `ApiClient` constructor
- **THEN** the `AuthState` parameter SHALL be typed as `IAuthState`

#### Scenario: AuthState depends on IBroadcastChannelService
- **WHEN** inspecting `AuthState` constructor
- **THEN** the `BroadcastChannelService` parameter SHALL be typed as `IBroadcastChannelService`

#### Scenario: Domain services depend on IApiClient and IQueryCacheService
- **WHEN** inspecting constructors of `ProductService`, `CategoryService`, `SaleService`, `OrderService`, `StoreCrudService`, `StoreProductClientService`, `StoreInventoryClientService`, `StorePricingClientService`, `MarketplaceClientService`, `StorefrontService`, `DashboardService`
- **THEN** the `ApiClient` parameter SHALL be typed as `IApiClient`
- **AND** the cache dependency SHALL be typed as `StoreCacheService` or `IQueryCacheService` as appropriate

#### Scenario: BarcodeScanService depends on IAuthState
- **WHEN** inspecting `BarcodeScanService` constructor
- **THEN** the `AuthState` parameter SHALL be typed as `IAuthState`

#### Scenario: CashShiftService depends on IApiClient and IQueryCacheService
- **WHEN** inspecting `CashShiftService` constructor
- **THEN** the `ApiClient` parameter SHALL be typed as `IApiClient`
- **AND** the cache dependency SHALL be typed as `IQueryCacheService`

#### Scenario: StoreSettingsService depends on interfaces
- **WHEN** inspecting `StoreSettingsService` constructor
- **THEN** the `ApiClient` parameter SHALL be typed as `IApiClient`
- **AND** the cache dependency SHALL be typed as `IQueryCacheService`
- **AND** the auth dependency SHALL be typed as `IAuthState`

#### Scenario: DateTimeZoneService depends on IStoreSettingsService
- **WHEN** inspecting `DateTimeZoneService` constructor
- **THEN** the settings dependency SHALL be typed as `IStoreSettingsService` instead of the concrete `StoreSettingsService`

### Verification checklist

- [ ] Service interfaces in Services/Abstractions — scenarios below stay green
- [ ] DI registration maps interfaces to implementations — scenarios below stay green
- [ ] Components and layouts inject interfaces — scenarios below stay green
- [ ] Services depend on interfaces instead of concrete classes — scenarios below stay green

