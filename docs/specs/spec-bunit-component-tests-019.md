---
spec_id: bunit-component-tests-019
title: bUnit Component Tests
status: implemented
created: 2026-09-16
---

# Spec: bUnit Component Tests (bunit-component-tests-019)

## Purpose

POS components (Cart, ProductSearch, CheckoutPanel) and key pages encode user-facing behavior — quantity rules, debounced search, keyboard navigation, pay-button state — that is invisible to service-level tests and too slow to exercise end-to-end. This spec scopes the bUnit component-test layer: each component and covered page renders in isolation with mocked services, so rendering, interaction, and lifecycle regressions surface in `tests/ArggonStores.Web.Tests` in milliseconds. Component conventions (mocked service wiring) reuse the fixtures API owned by `spec_id` storefront-test-fixtures-125; timing-stability and element-selection rules are owned by `spec_id` test-suite-determinism-129.

*Provenance: migrated from `openspec/specs/bunit-component-tests/spec.md` during the OpenSpec → ArggonManager governance migration (2026-09-16).*

## Synopsis

The Cart, ProductSearch, and CheckoutPanel components SHALL have bUnit tests covering empty state, item rendering with unit/weight summaries and selection highlight, quantity increment/decrement/remove/input rules, clear-cart, and CartState.OnChange subscribe/dispose lifecycle. ProductSearch SHALL additionally cover category loading (including graceful failure), 300 ms debounce, stale-search discard, loading state, result rendering with low-stock highlighting, keyboard navigation, selection callbacks, and category filtering. The `WeightEntryModal`, `Inventory`, `Dashboard`, `Storefront` pages/components and the storefront cart aside checkout button SHALL each have bUnit regression tests with mocked services. bUnit tests whose code paths reach the static `LocalStorage` JS-module cache SHALL join the non-parallel `LocalStorage` collection.

## Acceptance criteria

### Requirement: Cart component renders empty state
The Cart component SHALL display an empty state message when the cart has no items.

#### Scenario: Empty cart shows placeholder
- **WHEN** the Cart component renders with zero items
- **THEN** it displays "Escanea un producto para comenzar"
- **AND** no item list is rendered

#### Scenario: Empty cart hides quantity controls
- **WHEN** the Cart component renders with zero items
- **THEN** no increment, decrement, or remove buttons are present

### Requirement: Cart component renders item list
The Cart component SHALL display all cart items with product name, formatted price, and quantity controls.

#### Scenario: Renders multiple items
- **WHEN** the cart has multiple items
- **THEN** each item shows its product name, line total, and unit summary

#### Scenario: Item summary for unit products
- **WHEN** an item has UnitType "Unit"
- **THEN** the summary reads "×{quantity} @ ${unitPrice}"

#### Scenario: Item summary for weight products
- **WHEN** an item has UnitType "Weight" with a weight value
- **THEN** the summary reads "{weight}kg × ${price}/kg"

#### Scenario: Selected item has highlight class
- **WHEN** an item's index matches CartState.SelectedIndex
- **THEN** the item element has the CSS class "ring-2 ring-primary"

#### Scenario: Non-selected items lack highlight
- **WHEN** an item's index does not match CartState.SelectedIndex
- **THEN** the item element does NOT have "ring-2 ring-primary"

### Requirement: Cart component quantity increment
The Cart component SHALL increment item quantity when the "+" button is clicked.

#### Scenario: Increment unit item
- **WHEN** the user clicks "+" on a unit-type item
- **THEN** CartState.UpdateQuantity is called with (index, currentQuantity + 1)

#### Scenario: Increment weight item
- **WHEN** the user clicks "+" on a weight-type item
- **THEN** CartState.UpdateQuantity is called with (index, currentWeight + 0.5)

### Requirement: Cart component quantity decrement
The Cart component SHALL decrement item quantity when the "−" button is clicked.

#### Scenario: Decrement unit item above one
- **WHEN** the user clicks "−" on a unit item with quantity > 1
- **THEN** CartState.UpdateQuantity is called with (index, currentQuantity - 1)

#### Scenario: Decrement unit item to zero removes it
- **WHEN** the user clicks "−" on a unit item with quantity === 1
- **THEN** CartState.RemoveItem is called with the item index

#### Scenario: Decrement weight item
- **WHEN** the user clicks "−" on a weight item
- **THEN** CartState.UpdateQuantity is called with (index, max(0.1, currentWeight - 0.5))

### Requirement: Cart component remove item
The Cart component SHALL remove an item when the "×" button is clicked.

#### Scenario: Remove button calls service
- **WHEN** the user clicks "×" on an item
- **THEN** CartState.RemoveItem is called with that item's index

### Requirement: Cart component quantity input
The Cart component SHALL update quantity when the input field value changes.

#### Scenario: Valid quantity input
- **WHEN** the user enters a valid positive number in the quantity input
- **THEN** CartState.UpdateQuantity is called with the parsed value

#### Scenario: Quantity input of zero or negative
- **WHEN** the user enters a value ≤ 0 in the quantity input
- **THEN** CartState.RemoveItem is called

#### Scenario: Invalid quantity input
- **WHEN** the user enters a non-numeric value in the quantity input
- **THEN** no state mutation occurs

### Requirement: Cart component clear cart
The Cart component SHALL clear all items when "Vaciar Carrito" is clicked.

#### Scenario: Clear cart button
- **WHEN** the user clicks "Vaciar Carrito"
- **THEN** CartState.ClearCart is called

### Requirement: Cart component lifecycle
The Cart component SHALL subscribe to CartState.OnChange on init and unsubscribe on dispose.

#### Scenario: Subscribe on initialization
- **WHEN** the Cart component initializes
- **THEN** it subscribes to CartState.OnChange

#### Scenario: Unsubscribe on dispose
- **WHEN** the Cart component is disposed
- **THEN** it unsubscribes from CartState.OnChange

### Requirement: ProductSearch renders search input and category filter
The ProductSearch component SHALL render a search input and a category dropdown.

#### Scenario: Initial render
- **WHEN** the ProductSearch component renders
- **THEN** a search input with placeholder "Escanea código o busca por nombre..." is present
- **AND** a category select with default option "Todas las categorías" is present

### Requirement: ProductSearch loads categories on init
The ProductSearch component SHALL load categories from ICategoryService on initialization.

#### Scenario: Categories load successfully
- **WHEN** ProductSearch initializes and ICategoryService returns categories
- **THEN** the category dropdown is populated with those categories

#### Scenario: Categories load fails gracefully
- **WHEN** ProductSearch initializes and ICategoryService throws
- **THEN** the category dropdown shows only the default option
- **AND** no error is thrown to the caller

### Requirement: ProductSearch debounces search input
The ProductSearch component SHALL debounce search queries by 300ms before calling IProductService.

#### Scenario: Debounce waits 300ms
- **WHEN** the user types in the search input
- **THEN** IProductService.GetProductsAsync is NOT called immediately
- **AND** it IS called after a 300ms delay

#### Scenario: Multiple keystrokes reset debounce
- **WHEN** the user types multiple characters within 300ms
- **THEN** only one call to IProductService.GetProductsAsync is made after the last keystroke

### Requirement: ProductSearch handles concurrent search cancellation
The ProductSearch component SHALL discard stale search results when a new search starts.

#### Scenario: Race condition — latest search wins
- **WHEN** two searches are in-flight and the later one completes first
- **THEN** the earlier search result is discarded
- **AND** the UI shows the results of the later search

#### Scenario: Race condition — earlier search completes after later
- **WHEN** two searches are in-flight and the earlier one completes after the later one
- **THEN** the earlier result is discarded
- **AND** the UI retains the later search result

### Requirement: ProductSearch shows loading state
The ProductSearch component SHALL display a loading indicator while a search is in-flight.

#### Scenario: Loading indicator visible
- **WHEN** a search is in progress
- **THEN** "Buscando..." text is visible

#### Scenario: Loading indicator hidden after results
- **WHEN** the search completes
- **THEN** "Buscando..." is no longer visible

### Requirement: ProductSearch displays search results
The ProductSearch component SHALL display matching products with name, price, stock, and unit type.

#### Scenario: Results list
- **WHEN** search returns products
- **THEN** each product shows its name, formatted price, stock count, and unit type badge ("KG" or "Unit")

#### Scenario: Low stock warning
- **WHEN** a product's stock is at or below its MinStock
- **THEN** the stock text uses the secondary color

#### Scenario: No results message
- **WHEN** search returns zero products
- **THEN** "No se encontraron productos" is displayed

### Requirement: ProductSearch keyboard navigation
The ProductSearch component SHALL support ArrowUp, ArrowDown, Enter, and Escape for result navigation.

#### Scenario: ArrowDown navigates forward
- **WHEN** the user presses ArrowDown
- **THEN** the selection index increments (capped at last item)

#### Scenario: ArrowUp navigates backward
- **WHEN** the user presses ArrowUp
- **THEN** the selection index decrements (capped at -1)

#### Scenario: Enter selects highlighted product
- **WHEN** the user presses Enter with a selection index ≥ 0
- **THEN** SelectProduct is called for the highlighted product

#### Scenario: Escape clears search
- **WHEN** the user presses Escape
- **THEN** search term is cleared and results are hidden

### Requirement: ProductSearch product selection
The ProductSearch component SHALL invoke the appropriate callback when a product is selected.

#### Scenario: Select unit product
- **WHEN** the user selects a product with UnitType "Unit"
- **THEN** OnProductSelect is invoked with the product

#### Scenario: Select weight product
- **WHEN** the user selects a product with UnitType "Weight"
- **THEN** OnWeightRequired is invoked with the product

### Requirement: ProductSearch category filter
The ProductSearch component SHALL include the selected category ID in search queries.

#### Scenario: Filter by category
- **WHEN** the user selects a category and types a search term
- **THEN** IProductService.GetProductsAsync is called with the selected categoryId

#### Scenario: All categories
- **WHEN** the user has "Todas las categorías" selected
- **THEN** IProductService.GetProductsAsync is called with null categoryId

### Requirement: CheckoutPanel displays totals
The CheckoutPanel component SHALL display subtotal, tax, and total from CartState.

#### Scenario: Shows subtotal, tax, and total
- **WHEN** the cart has items
- **THEN** subtotal, tax, and total are displayed and formatted as currency

#### Scenario: Empty cart shows zero values
- **WHEN** the cart has no items
- **THEN** subtotal, tax, and total show $0.00

### Requirement: CheckoutPanel pay button
The CheckoutPanel component SHALL enable or disable the pay button based on cart state.

#### Scenario: Pay button disabled when cart empty
- **WHEN** the cart has no items
- **THEN** the pay button has the disabled attribute

#### Scenario: Pay button enabled when cart has items
- **WHEN** the cart has items
- **THEN** the pay button does NOT have the disabled attribute

#### Scenario: Pay click invokes callback
- **WHEN** the user clicks "PAGAR AHORA"
- **THEN** OnPayClick is invoked

### Requirement: CheckoutPanel lifecycle
The CheckoutPanel component SHALL subscribe to CartState.OnChange on init and unsubscribe on dispose.

#### Scenario: Subscribe on initialization
- **WHEN** CheckoutPanel initializes
- **THEN** it subscribes to CartState.OnChange

#### Scenario: Unsubscribe on dispose
- **WHEN** CheckoutPanel is disposed
- **THEN** it unsubscribes from CartState.OnChange

### Requirement: WeightEntryModal input is covered by bUnit tests
The `WeightEntryModal` component SHALL have bUnit regression tests covering the weight input behavior.

#### Scenario: Typing multi-digit weight keeps raw text and confirms value
- **WHEN** a bUnit test types "15" into the weight input and confirms
- **THEN** the input value remains "15"
- **AND** `OnConfirm` is invoked with 15

#### Scenario: Appending a digit keeps the full number
- **WHEN** a bUnit test types "8" and then "81" into the weight input
- **THEN** the input value remains "81"
- **AND** `OnConfirm` is invoked with 81

#### Scenario: Decimal weight is parsed with invariant culture
- **WHEN** a bUnit test types "1.5" into the weight input and confirms
- **THEN** `OnConfirm` is invoked with 1.5

#### Scenario: Increment button updates the input text
- **WHEN** a bUnit test clicks "+" on the weight input
- **THEN** the input value reflects the incremented weight (e.g. "0.1")

### Requirement: Inventory page is covered by bUnit tests
The `Inventory` page SHALL have bUnit behavior tests covering product list rendering and product management interactions with mocked services.

#### Scenario: Inventory page renders products from mocked service
- **WHEN** a bUnit test renders the Inventory page with a mocked product service returning products
- **THEN** the product list renders with the returned products

#### Scenario: Inventory page shows an empty state
- **WHEN** a bUnit test renders the Inventory page with a mocked product service returning no products
- **THEN** an empty state is displayed

#### Scenario: Inventory page opens the product form modal
- **WHEN** a bUnit test triggers product creation or editing
- **THEN** the product form modal opens and saving invokes the mocked service

### Requirement: Dashboard page is covered by bUnit tests
The `Dashboard` page SHALL have bUnit behavior tests covering metrics rendering with a mocked dashboard service.

#### Scenario: Dashboard renders metrics from mocked service
- **WHEN** a bUnit test renders the Dashboard page with a mocked dashboard service returning metrics
- **THEN** the metric values render

#### Scenario: Dashboard handles empty or loading state
- **WHEN** a bUnit test renders the Dashboard page with a mocked service returning no data or while loading
- **THEN** the page renders without error and shows the appropriate state

### Requirement: Storefront page is covered by bUnit tests
The `Storefront` page SHALL have bUnit behavior tests covering product listing and add-to-cart with mocked services.

#### Scenario: Storefront renders products from mocked service
- **WHEN** a bUnit test renders the Storefront page with a mocked service returning products
- **THEN** the product list renders

#### Scenario: Storefront add-to-cart invokes the cart service
- **WHEN** a bUnit test adds a product to the cart
- **THEN** the cart service is invoked with the product

#### Scenario: Storefront blocks out-of-stock selection
- **WHEN** a bUnit test attempts to select an out-of-stock product
- **THEN** the selection is blocked

#### Scenario: Storefront cart renders quantity correctly (not as literal)
- **WHEN** a bUnit test adds a product with quantity 2 to the cart
- **THEN** the cart line displays "x2" (interpolated quantity, not the literal "x@item.Quantity")

### Requirement: bUnit and service tests sharing the static LocalStorage cache run non-concurrently
bUnit component tests and service tests whose code paths reach the static `LocalStorage` JS-module cache (directly or indirectly through `AuthState`, cart state services, or rendered components) SHALL belong to the dedicated non-parallel `LocalStorage` test collection.

#### Scenario: Indirect consumer joins the collection
- **WHEN** a test constructs `AuthState` or renders a component that reads/writes LocalStorage-backed state
- **THEN** the test class is annotated with the `LocalStorage` collection and never runs concurrently with tests that reset the static module cache

#### Scenario: Page tests using LocalStorage state run serialized against cache resets
- **WHEN** page-level bUnit tests (storefront, checkout) execute while LocalStorage-resetting tests run in the same suite
- **THEN** the two groups never overlap in time

#### Scenario: Isolation mechanism is owned by the determinism spec
- **WHEN** a question arises about how the `LocalStorage` collection resets state or why parallelism is disabled only for that collection
- **THEN** the reset mechanism and parallelism rules are governed by `spec_id` test-suite-determinism-129, not restated here

### Requirement: Storefront cart aside checkout button reflects empty cart
The storefront cart aside (`StorefrontCartAside`) SHALL disable the checkout button when the cart has no items, and the behavior SHALL be covered by a bUnit component test.

#### Scenario: Checkout button disabled when cart is empty
- **WHEN** a bUnit test renders the storefront cart aside with an empty cart
- **THEN** the "Finalizar Compra" button has the `disabled` attribute

#### Scenario: Checkout button enabled when cart has items
- **WHEN** a bUnit test renders the storefront cart aside with at least one cart item
- **THEN** the "Finalizar Compra" button does NOT have the `disabled` attribute

### Verification checklist

- [ ] Cart component renders empty state — scenarios below stay green
- [ ] Cart component renders item list — scenarios below stay green
- [ ] Cart component quantity increment — scenarios below stay green
- [ ] Cart component quantity decrement — scenarios below stay green
- [ ] Cart component remove item — scenarios below stay green
- [ ] Cart component quantity input — scenarios below stay green
- [ ] Cart component clear cart — scenarios below stay green
- [ ] Cart component lifecycle — scenarios below stay green
- [ ] ProductSearch renders search input and category filter — scenarios below stay green
- [ ] ProductSearch loads categories on init — scenarios below stay green
- [ ] ProductSearch debounces search input — scenarios below stay green
- [ ] ProductSearch handles concurrent search cancellation — scenarios below stay green
- [ ] ProductSearch shows loading state — scenarios below stay green
- [ ] ProductSearch displays search results — scenarios below stay green
- [ ] ProductSearch keyboard navigation — scenarios below stay green
- [ ] ProductSearch product selection — scenarios below stay green
- [ ] ProductSearch category filter — scenarios below stay green
- [ ] CheckoutPanel displays totals — scenarios below stay green
- [ ] CheckoutPanel pay button — scenarios below stay green
- [ ] CheckoutPanel lifecycle — scenarios below stay green
- [ ] WeightEntryModal input is covered by bUnit tests — scenarios below stay green
- [ ] Inventory page is covered by bUnit tests — scenarios below stay green
- [ ] Dashboard page is covered by bUnit tests — scenarios below stay green
- [ ] Storefront page is covered by bUnit tests — scenarios below stay green
- [ ] bUnit and service tests sharing the static LocalStorage cache run non-concurrently — scenarios below stay green
- [ ] Storefront cart aside checkout button reflects empty cart — scenarios below stay green

