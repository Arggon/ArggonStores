---
spec_id: inventory-table-mobile-058
title: Inventory Table Mobile
status: implemented
created: 2026-09-16
---

# Spec: Inventory Table Mobile (inventory-table-mobile-058)

## Purpose

Make the manager Inventory product table (`/inventory/products`) fully usable on phones: the table adapts to the viewport instead of scrolling sideways, and each row offers predictable edit entry points — one edit button per row, plus tap-to-open price and stock modals with the value ready to overwrite. Scope covers viewport adaptation, column collapse, row alignment, and the price/stock editing modals; the extracted modal components themselves are owned by `inventory-component-decomposition-056`, and the shared pager below the table by `shared-pager-navigation-102`.

## Synopsis

The Inventory product table SHALL fit a 360 px viewport without horizontal scrolling: the Estado and Código columns SHALL render only at 1024 px and wider, and below that breakpoint the product's SKU SHALL appear under the name inside the Producto cell. All table content SHALL be left-aligned on every viewport. Each row SHALL expose exactly one edit button that opens the Edit Product modal; the price and stock cell values SHALL be tappable and SHALL open the Editar Precio / Editar Stock modals with the input focused and its content selected. Saving a price or stock change SHALL persist it through the store pricing/inventory services, refresh the list, and show a success toast; an unparseable stock value SHALL be rejected by restoring the current value in the input without closing the modal; a failed persistence call SHALL log a warning and leave the modal open. Modal components are extracted per `inventory-component-decomposition-056`.

## Acceptance criteria

### Requirement: Inventory table fits the viewport without lateral scrolling
The Inventory page product table SHALL fit within the viewport width at common mobile sizes (from 360 px up) without horizontal scrolling, by adapting which columns render per breakpoint instead of scrolling its container.

#### Scenario: Viewing the table at 360 px width
- **WHEN** a manager opens the Inventory page at a 360 px wide viewport
- **THEN** the product list shows no horizontal overflow

#### Scenario: Desktop rendering is unchanged in structure
- **WHEN** the Inventory page renders at a viewport of 1024 px or wider
- **THEN** all columns (Producto, Código, Precio, Stock, Estado, Acciones) are present

### Requirement: Secondary columns collapse below desktop breakpoint
The **Estado** and **Código** columns SHALL be visible only at viewports of 1024 px or wider. Below that breakpoint, the product's SKU SHALL be shown inside the Producto cell beneath the product name so the information stays reachable without a separate column.

#### Scenario: Estado column visibility follows breakpoint
- **WHEN** the viewport is narrower than 1024 px
- **THEN** the Estado header and status badges do not render
- **WHEN** the viewport is 1024 px or wider
- **THEN** the Estado column renders with each product's active/inactive badge

#### Scenario: SKU merges into the product cell on narrow viewports
- **WHEN** the viewport is narrower than 1024 px
- **THEN** each row shows the product name with its SKU on a second line inside the Producto cell
- **AND** the standalone Código column does not render

### Requirement: Table content is left-aligned on every viewport
All inventory table text — headers, product cells, price, stock, badges and action buttons — SHALL be left-aligned on all viewports.

#### Scenario: Inspecting column alignment
- **WHEN** the Inventory table renders at any viewport width
- **THEN** every column header aligns with the left edge of its column content

### Requirement: Rows expose a single edit entry point
Each inventory row SHALL expose exactly one action button that opens the Edit Product modal. Stock, price and delete actions SHALL NOT appear as row-level buttons.

#### Scenario: Inspecting row actions
- **WHEN** a product row renders
- **THEN** it shows a single edit control opening the Edit Product modal for that product

### Requirement: Tapping price or stock opens its dedicated editing modal
Tapping the price value or the stock value of a product row SHALL open the corresponding editing modal (Editar Precio / Editar Stock) with the input focused and the current value selected, ready to be overwritten.

#### Scenario: Tapping the price value
- **WHEN** a manager taps the price value of a product row
- **THEN** the Editar Precio modal opens showing the current price
- **AND** the price input receives focus with its value selected

#### Scenario: Tapping the stock value
- **WHEN** a manager taps the stock value of a product row
- **THEN** the Editar Stock modal opens showing the stored quantity formatted per unit type
- **AND** the stock input receives focus with its value selected

#### Scenario: Saving from an editing modal persists the change
- **WHEN** a manager confirms a new value in the Editar Precio or Editar Stock modal
- **THEN** the change persists through the store product price / store inventory services and the list refreshes with a success toast

#### Scenario: Stock save fails
- **WHEN** `StoreService.UpdateInventoryAsync` throws while saving from the Editar Stock modal
- **THEN** the failure is logged as a warning with the product id
- **AND** the modal stays open with the entered value; no success toast is shown

#### Scenario: Unparseable stock value
- **WHEN** a manager enters a non-numeric stock value in the Editar Stock modal and confirms
- **THEN** the save is blocked, the input is restored to the product's current formatted stock, and the modal stays open

### Requirement: Stock is editable within the Edit Product modal
The Edit Product modal SHALL include a Stock input pre-filled with the product's current stored quantity when opened in edit mode. Saving the modal SHALL update the product fields and persist a changed stock through the store inventory service while preserving the existing minimum stock. An unparseable stock value SHALL block the save without losing the modal state. The Stock input SHALL NOT render when creating a new product.

> **Implemented** (task-inventory-form-missing-stock-input-and-dead-modals):
> `ProductFormModal` renders a Stock input in edit mode (when a store context is
> available), pre-filled from the product's current stock and normalized per unit
> type on save; a changed stock persists through `UpdateInventoryAsync` with the
> existing minimum stock preserved. The standalone Editar Stock modal remains for
> quick inline edits from the table.

#### Scenario: Opening the edit modal for an existing product
- **WHEN** a manager opens the Edit Product modal for a unit item whose stored stock is 85.000
- **THEN** the Stock input shows `85`

#### Scenario: Saving with a changed stock
- **WHEN** a manager changes stock to 90 and saves the modal
- **THEN** the product updates and the store inventory for that product becomes 90 with its previous minimum stock preserved

### Requirement: Deletion lives in the Edit Product modal behind a confirmation
The Edit Product modal SHALL expose a full-width red **Eliminar Producto** button above Cancel/Guardar when open in edit mode. Activating it SHALL first show a confirmation dialog stating that the product will be permanently removed from the inventory record, with **Eliminar** and **Cancelar** actions. The dialog SHALL NOT appear when creating a new product.

> **Implemented** (task-inventory-form-missing-stock-input-and-dead-modals):
> `ProductFormModal` exposes the full-width red **Eliminar Producto** button in
> edit mode and raises `OnDelete`; the inventory page opens the existing
> `InventoryDeleteConfirmation` dialog on that event.

#### Scenario: Requesting deletion
- **WHEN** a manager taps Eliminar Producto in the Edit Product modal
- **THEN** a confirmation overlay appears reading "Eliminarás este producto permanentemente de tu registro de inventario" with Eliminar and Cancelar options

#### Scenario: Confirming deletion
- **WHEN** a manager taps Eliminar in the confirmation dialog
- **THEN** the product is deleted, both dialogs close, and the list refreshes with a success toast

#### Scenario: Cancelling deletion
- **WHEN** a manager taps Cancelar in the confirmation dialog
- **THEN** the confirmation closes and the Edit Product modal remains open with unsaved changes intact

### Requirement: Description is edited in a dedicated sub-modal
The Edit Product modal SHALL present Descripción as a compact clickable field (label and edit icon only). Activating it SHALL open a Descripción sub-modal with a large text area focused and, if the description is non-empty, its content selected. Guardar SHALL apply the trimmed text back to the form (an empty draft clears the description); Cancelar SHALL discard the draft without altering the form.

> **Implemented** (task-inventory-form-missing-stock-input-and-dead-modals):
> `ProductFormModal` presents Descripción as a compact clickable field that opens
> the `InventoryDescriptionModal` sub-modal in place; Guardar applies the trimmed
> text to the form, Cancelar discards it. The sub-modal is no longer wired (dead)
> at the page level.

#### Scenario: Editing a long description
- **WHEN** a manager activates the Descripción field in the Edit Product modal
- **THEN** a Descripción modal opens with a multi-line text area containing the current description, focused with content selected

#### Scenario: Cancelling a description edit
- **WHEN** a manager edits the description draft and taps Cancelar
- **THEN** the sub-modal closes and the product form keeps the original description

### Verification checklist

- [ ] Inventory table fits the viewport without lateral scrolling — scenarios below stay green
- [ ] Secondary columns collapse below desktop breakpoint — scenarios below stay green
- [ ] Table content is left-aligned on every viewport — scenarios below stay green
- [ ] Rows expose a single edit entry point — scenarios below stay green
- [ ] Tapping price or stock opens its dedicated editing modal — scenarios below stay green
- [ ] Stock is editable within the Edit Product modal — scenarios below stay green
- [ ] Deletion lives in the Edit Product modal behind a confirmation — scenarios below stay green
- [ ] Description is edited in a dedicated sub-modal — scenarios below stay green

