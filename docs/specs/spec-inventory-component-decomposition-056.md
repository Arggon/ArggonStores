---
spec_id: inventory-component-decomposition-056
title: Inventory Component Decomposition
status: implemented
created: 2026-09-16
---

# Spec: Inventory Component Decomposition (inventory-component-decomposition-056)

## Purpose

# Inventory Component Decomposition Specification

Decompose large "God components" in the Blazor WASM frontend by extracting inline modals into separate components, splitting views into orchestrators, consolidating duplicated DTOs, and removing dead code. This improves maintainability, testability, and adherence to the 200-line component threshold.

## Design

Migrated verbatim from `openspec/specs/inventory-component-decomposition/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`inventory-component-decomposition` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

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

