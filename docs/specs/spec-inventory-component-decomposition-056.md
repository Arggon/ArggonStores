---
spec_id: inventory-component-decomposition-056
title: Inventory Component Decomposition
status: implemented
created: 2026-09-16
---

# Spec: Inventory Component Decomposition (inventory-component-decomposition-056)

## Purpose

Keep Blazor components maintainable and testable by decomposing the frontend's largest "God components": inline modals become separate components under a common `IsOpen`/`OnClose` contract, views split into orchestrator plus child views, duplicated DTOs collapse into `ArggonStores.Shared`, and dead code is deleted. Invariant: extraction is behavior-preserving — routes, rendered markup, and user-visible flows must not change. The general 200-line code-behind rule is owned by `blazor-code-quality-012`; this spec covers the concrete decomposition targets.

## Synopsis

`Inventory.razor` SHALL be an orchestrator that renders only its header, stat card, search/filter bar, product table, and references to extracted modal components (`ProductFormModal`, `InventoryCategoryModal`, `InventoryStockModal`, `InventoryPriceModal`, `InventoryDeleteConfirmation`, `InventoryDescriptionModal`, `ProductPicker`, `Toast`), each communicating via `[Parameter]` data and `EventCallback` events with the `IsOpen`/`OnClose`/`OnSuccess` pattern. `Storefront.razor` SHALL be an orchestrator that renders `StorefrontOrderConfirmation` when an order confirmation or payment return is active and the catalog view otherwise. `PendingOrdersSidebar` SHALL follow the partial code-behind pattern. The ten CashShift DTO types SHALL be defined once in `ArggonStores.Shared/CashShift/CashShift.cs` and consumed by both the Blazor client and the API Application layer, with the local copies deleted. Unused model types (`ApiResponse<T>`, `PaymentResult.cs`) SHALL be removed.

## Acceptance criteria

### Requirement: Inventory modals are extracted as separate components
Each inline modal in `Inventory.razor` MUST be extracted into its own `.razor` + `.razor.cs` component under `Components/Inventory/`. The parent component MUST communicate with each extracted modal via `[Parameter]` for data and `EventCallback` for events, following the existing `IsOpen` + `OnClose` + `OnSuccess` pattern used by `ProductFormModal` and `ProductPicker`.

#### Scenario: Product modal delegates to existing ProductFormModal
- **WHEN** the user clicks "Agregar Producto" or edits an existing product
- **THEN** `Inventory.razor` renders `<ProductFormModal>` (the existing extracted component)
- **AND** no inline product form markup remains in `Inventory.razor`
- **AND** the `ProductFormData` nested class is removed from `Inventory.razor.cs`

#### Scenario: Category modal is extracted
- **WHEN** the user clicks "Gestionar Categorías"
- **THEN** `Inventory.razor` renders `<InventoryCategoryModal>` with `IsOpen="showCategoryModal"`
- **AND** `InventoryCategoryModal` owns its category CRUD logic
- **AND** `InventoryCategoryModal` fires `EventCallback OnClose` and `EventCallback OnSuccess` to notify the parent

#### Scenario: Stock modal is extracted
- **WHEN** the user clicks the stock edit button on a product row
- **THEN** `Inventory.razor` renders `<InventoryStockModal>` with the product's current stock
- **AND** the stock modal manages its own focus logic via `ElementReference` and `OnAfterRenderAsync`
- **AND** changes are communicated back via `EventCallback<int> OnStockSaved`

#### Scenario: Price modal is extracted
- **WHEN** the user clicks the price edit button on a product row
- **THEN** `Inventory.razor` renders `<InventoryPriceModal>` with the product's current price
- **AND** changes are communicated back via `EventCallback<decimal> OnPriceSaved`

#### Scenario: Delete confirmation is extracted
- **WHEN** the user clicks the delete button on a product row
- **THEN** `Inventory.razor` renders `<InventoryDeleteConfirmation>` with the product to delete
- **AND** confirmation fires `EventCallback OnConfirmDelete` and cancellation fires `EventCallback OnClose`

#### Scenario: Description modal is extracted
- **WHEN** the user clicks the description edit button
- **THEN** `Inventory.razor` renders `<InventoryDescriptionModal>` with the current description text
- **AND** save fires `EventCallback<string> OnDescriptionSaved`

#### Scenario: Toast notification uses existing Toast component
- **WHEN** a success or error message needs to be displayed
- **THEN** `Inventory.razor` uses the existing `Components/UI/Toast.razor` component
- **AND** no inline toast markup remains in `Inventory.razor`

### Requirement: No inline modal logic remains in Inventory.razor
After extraction, `Inventory.razor` MUST contain only the page header, stats card, search/filter bar, products table, and component references to extracted modals. The code-behind MUST contain only orchestration logic (opening/closing modals, loading data, coordinating refreshes).

#### Scenario: Inventory.razor is under 200 lines of markup
- **WHEN** all modals are extracted
- **THEN** `Inventory.razor` markup is under 200 lines
- **AND** `Inventory.razor.cs` code-behind is under 300 lines

### Requirement: Storefront views are split into separate components
`Storefront.razor` MUST be split into two view components and an orchestrator. The orchestrator decides which view to render based on application state.

#### Scenario: Orchestrator selects order confirmation view
- **WHEN** `orderConfirmation` is not null or `paymentReturnOrderId` is present
- **THEN** `Storefront.razor` renders `<StorefrontOrderConfirmation>`
- **AND** the catalog view is not rendered

#### Scenario: Orchestrator selects catalog view
- **WHEN** no order confirmation is active
- **THEN** `Storefront.razor` renders `<StorefrontCatalog>`
- **AND** the order confirmation view is not rendered

#### Scenario: Storefront orchestrator is under 150 lines
- **WHEN** the split is complete
- **THEN** `Storefront.razor` (markup + code-behind combined) is under 150 lines

> **Update (task-decompose-pages-over-size-budget-storefront-inventory):** the
> storefront catalog view is now extracted: `StorefrontCatalog`
> (`Components/Storefront/`) owns the catalog plane (hero, search, filters,
> products, pagination, weight modal, cart aside + checkout, toast host), and the
> orchestrator selects the view through the component's `CatalogActive` gate — the
> catalog component stays mounted so a payment-return deep link still boots the
> catalog exactly once in the background and "Crear Otro Pedido" re-reveals it
> with retained state.
>
> **Update (task-split-storefront-catalog-data-plane):** the catalog data plane is
> now a dedicated class, `StorefrontCatalogDataPlane`
> (`Components/Storefront/`): store/categories/products loading, `?page` URL sync,
> search/debounce, category filters and the request-staleness guards, leaving
> `StorefrontCatalog.razor.cs` as the view plane (807 → 395 lines). The data plane
> is a component-owned helper (the `SearchDebounceScheduler` pattern), not a
> DI-registered state container: the catalog component instance is the unit of
> per-visit state and the data plane's lifetime must cascade with the component's
> disposal (pinned by the debounce/disposal tests). The toast host moved to the
> `StorefrontToastHost` child and the boot order-token sweep to
> `OrderTokenStorage` (the class owning the envelope contract). The same
> data-plane pattern was applied to the inventory page (`InventoryDataPlane`,
> `Components/Inventory/`): 475 → 315 lines. Line-budget scenarios remain
> exceeded and stay recorded per ADR-0001 rule 3:
> - Storefront orchestrator (Storefront.razor + .razor.cs, 344 lines combined vs
>   the 150-line scenario): unchanged by the data-plane split — the page never
>   held catalog data-plane code. Its body is the payment-return, orphan-orderId,
>   order-token envelope and init_point host-validation contracts that merged
>   after this spec's estimate and which this spec's orchestrator definition
>   assigns to the page; cutting it under budget means extracting a
>   payment-flow state class (a re-architecture deliberately not done here).
> - StorefrontCatalog.razor.cs (395 vs the ~300 goal of the split task): the
>   residual is the view plane — injected services, parameters/events, the
>   weight-entry/cart-add flow, customer-session→cart rebinding and the checkout
>   reveal — whose extraction into further classes/components would be forced.
> - Inventory.razor.cs (315 vs the 300-line budget): the remaining body is modal
>   open/close orchestration, toast state and boot glue — orchestration by this
>   spec's own definition; further reduction would mean splitting one-line modal
>   handlers into micro-components (forced).

### Requirement: PendingOrdersSidebar uses code-behind pattern
`PendingOrdersSidebar.razor` MUST be split into `.razor` markup and `.razor.cs` code-behind, following the same partial class pattern used by `Inventory.razor.cs` and `Storefront.razor.cs`.

#### Scenario: PendingOrdersSidebar is split
- **WHEN** `PendingOrdersSidebar.razor` has an inline `@code` block exceeding 200 lines
- **THEN** the logic is moved into a partial code-behind `.razor.cs` class

### Requirement: CashShift DTOs consolidated in Shared
The 10 CashShift types MUST be defined once in `ArggonStores.Shared/CashShift/CashShift.cs` and consumed by both the Blazor project and the API Application layer. The local copies in `Models/CashShift.cs` and `Application/Stores/CashShiftDtos.cs` MUST be deleted.

#### Scenario: Single source of truth for CashShift DTOs
- **WHEN** `CashShiftService.cs` in Blazor references a CashShift DTO
- **THEN** it uses `ArggonStores.Shared.CashShift.*` namespace
- **AND** no `ArggonStores.Web.Models.CashShift` types remain

#### Scenario: API uses Shared CashShift DTOs
- **WHEN** the API Application layer handles cash shift requests
- **THEN** it references `ArggonStores.Shared.CashShift.*`
- **AND** `Application/Stores/CashShiftDtos.cs` is deleted

### Requirement: Dead code is removed
Unused types in `Models/` MUST be deleted.

#### Scenario: ApiResponse<T> is removed
- **WHEN** inspecting `Models/Common.cs`
- **THEN** `ApiResponse<T>` is not defined
- **AND** no compilation errors occur

#### Scenario: PaymentResult.cs is removed
- **WHEN** inspecting `Models/PaymentResult.cs`
- **THEN** the file does not exist
- **AND** all consumers reference `MercadoPagoPaymentBrick.PaymentSubmitResult` instead

### Verification checklist

- [ ] Inventory modals are extracted as separate components — scenarios below stay green
- [ ] No inline modal logic remains in Inventory.razor — scenarios below stay green
- [ ] Storefront views are split into separate components — scenarios below stay green
- [ ] PendingOrdersSidebar uses code-behind pattern — scenarios below stay green
- [ ] CashShift DTOs consolidated in Shared — scenarios below stay green
- [ ] Dead code is removed — scenarios below stay green

