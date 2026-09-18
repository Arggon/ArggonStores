---
spec_id: pos-stock-validation-081
title: POS Stock Validation
status: implemented
created: 2026-09-16
---

# Spec: POS Stock Validation (pos-stock-validation-081)

## Purpose

Define stock-aware quantity entry in the POS: the unit-product modal and cart-line editing are both limited to the available stock, with inline validation and out-of-stock blocking.

## Synopsis

Stock-aware quantity entry in the POS: the unit-product modal, weight-entry modal, and cart-line editing all cap quantities at the available stock, computed from the product's store stock minus what is already in the cart, and never negative. Modals show the available stock and disable adding when out of stock; both modals delegate quantity entry to the shared stepper, which snaps committed values onto the canonical grid (whole units for the unit-product modal, the 0.01 kg grid for the weight-entry modal) and clamps them at the available stock (an inline stock error remains only as a defensive path when the stock shrinks after render); the unit-product quantity input selects its value on focus so typing replaces rather than appends. Each cart line records the product's stock snapshot at add time and cart-line editing (steppers, manual input, merges) clamps to that snapshot; weight lines follow the same rules on the canonical 0.01 kg grid (up to 2 decimal places) without flooring. Out-of-stock products are blocked from selection in search results, and all stock-aware guards reflect stock mutations completed in other tabs of the same browser. This spec owns only the client-side limits; if a sale is still submitted beyond stock, the authoritative server-side rejection is owned by `pos-stock-atomic-deduction-080`.

## Acceptance criteria

### Requirement: Dynamic quantity limit based on available stock

The unit-product quantity modal SHALL limit the maximum selectable quantity to the available stock for that product, with no fixed two-digit cap. The available stock SHALL be computed as the product's store stock (`ProductDto.Stock`, floored to an integer) minus the quantity of the same product already present in the cart, and SHALL never be negative.

#### Scenario: Quantity limited to available stock

- **WHEN** a user opens the unit-product modal for a product with stock 5
- **THEN** the maximum selectable quantity SHALL be 5

#### Scenario: Quantity allowed beyond two digits when stock permits

- **WHEN** a product has stock 130 and a user types 100
- **THEN** the modal SHALL accept 100 as a valid quantity

#### Scenario: Stock already in cart is subtracted

- **WHEN** a product has stock 5 and 3 units of that product are already in the cart
- **THEN** the maximum selectable quantity SHALL be 2

#### Scenario: Zero available stock

- **WHEN** a product has no remaining available stock
- **THEN** the maximum selectable quantity SHALL be 0 and adding to the cart SHALL be blocked

### Requirement: Inline stock validation

The unit-product modal's stepper SHALL clamp typed and button-entered quantities at the available stock, so a quantity entered above the stock is committed at the stock cap. An inline stock error SHALL remain only as a defensive path (available stock shrinking after render) that disables the "Agregar al Carrito" button and indicates the available stock.

#### Scenario: Quantity above stock is clamped at commit

- **WHEN** a user types a quantity greater than the available stock (e.g. "5" with 1 unit available) and commits it
- **THEN** the committed quantity SHALL be clamped to the available stock (1), no inline error SHALL be shown, and the "Agregar al Carrito" button SHALL add the clamped quantity

#### Scenario: Over-stock draft keeps the defensive error

- **WHEN** the draft quantity exceeds the available stock because the stock shrank after render and the user presses "Agregar al Carrito"
- **THEN** the modal SHALL display an inline error message indicating the available stock, disable the button, and not add the item

#### Scenario: Stepper respects the stock limit

- **WHEN** a user taps the increment button and the current quantity equals the available stock
- **THEN** the quantity SHALL not increase beyond the available stock

### Requirement: Stock state displayed in modal

The modal SHALL display the available stock for the product and reflect stock state in the "En Stock" / "Sin Stock" badge, where "Sin Stock" is shown when no units are available to add.

#### Scenario: Available stock shown

- **WHEN** a user opens the unit-product modal
- **THEN** the modal SHALL display the available stock quantity for that product

#### Scenario: Out of stock badge

- **WHEN** a product has zero available stock
- **THEN** the modal SHALL show the "Sin Stock" badge and disable adding to the cart

### Requirement: Defensive validation on confirm

Adding to the cart SHALL be rejected (without invoking the confirm callback) when the entered quantity is not within the valid range of 1 to the available stock.

#### Scenario: Confirm rejects invalid quantity

- **WHEN** a user confirms a quantity that exceeds the available stock
- **THEN** the modal SHALL not add the item and SHALL show the inline stock error

### Requirement: Quantity input selects its value on focus

The quantity input in the unit-product modal SHALL select its entire current value whenever it receives focus, so that typing a digit replaces the existing value instead of appending to it. This SHALL apply both when the modal opens (programmatic focus) and when the user clicks or tabs into the input.

#### Scenario: Typing replaces the default value on modal open

- **WHEN** a user opens the unit-product modal (quantity defaults to `1`) and types `4`
- **THEN** the input SHALL contain `4` (the default `1` is replaced, not appended as `14`)

#### Scenario: Clicking the input selects its value

- **WHEN** a user clicks on the quantity input that already contains a value (e.g. `5`)
- **THEN** the entire value SHALL be selected
- **AND** typing `2` SHALL replace the value with `2`

#### Scenario: Programmatic focus selects the value on open

- **WHEN** the unit-product modal opens and focuses the quantity input
- **THEN** the default value `1` SHALL be selected in the input

### Requirement: Cart line quantity limited by available stock

Cart line editing SHALL NOT allow a product's quantity to exceed the product's store stock. The stock limit for a unit cart line SHALL be derived from the `Stock` snapshot recorded on that line when the product was added to the cart, floored to an integer. The stock limit for a weight cart line SHALL be derived from the line's `Stock` snapshot in kg, without flooring.

#### Scenario: Unit increment disabled at the stock cap

- **WHEN** a unit cart line has a quantity equal to its stock snapshot (e.g. stock 5, quantity 5) and the cashier taps the `+` stepper
- **THEN** the quantity SHALL NOT increase beyond the stock snapshot

#### Scenario: Unit increment allowed below the stock cap

- **WHEN** a unit cart line has a quantity below its stock snapshot (e.g. stock 5, quantity 3) and the cashier taps the `+` stepper
- **THEN** the quantity SHALL increase by one and SHALL NOT exceed the stock snapshot

#### Scenario: Unit manual input clamped to the stock cap

- **WHEN** a cashier types a quantity above the stock snapshot into a unit cart line's quantity input
- **THEN** the cart SHALL clamp the quantity to the stock snapshot

#### Scenario: Unit merged quantity clamped to stock

- **WHEN** a cashier adds a unit product already in the cart such that the merged quantity would exceed the product's stock
- **THEN** the merged quantity SHALL be clamped to the product's stock

#### Scenario: Weight increment disabled at the stock cap

- **WHEN** a weight cart line has a weight equal to its stock snapshot (e.g. stock 5 kg, weight 5 kg) and the cashier taps the `+` stepper
- **THEN** the weight SHALL NOT increase beyond the stock snapshot

#### Scenario: Weight increment allowed below the stock cap

- **WHEN** a weight cart line has a weight below its stock snapshot (e.g. stock 5 kg, weight 3 kg) and the cashier taps the `+` stepper
- **THEN** the weight SHALL increase by the 0.1 kg button increment and SHALL NOT exceed the stock snapshot

#### Scenario: Weight manual input clamped to the stock cap

- **WHEN** a cashier types a weight above the stock snapshot into a weight cart line's quantity input
- **THEN** the cart SHALL clamp the weight to the stock snapshot

### Requirement: Cart-line weight edits are grid-valid

Cart-line weight editing in the POS SHALL snap the committed weight to the canonical 0.01 kg grid (`CartItem.QuantityGridFor`, owned by `server-cart-unit-type-095`: at most 2 decimal places) before applying it, including values typed into the cart line's number input (whose `step` attribute does not constrain committed values). Restored POS carts SHALL normalize persisted weight lines onto the canonical grid on load, so the checkout payload can never carry a quantity the server's sale validation would reject for granularity; a persisted quantity that would snap to zero (below half the grid unit, i.e. below 0.005 kg) SHALL be dropped on restore, and a sub-grid committed edit SHALL remove the line. On-grid values (including two-decimal weights like 1.55) SHALL be unchanged. The stock clamp SHALL still apply after snapping, and the server's sale validation SHALL remain authoritative for anything still rejected (e.g. an off-grid stock snapshot).

#### Scenario: Typed off-grid cart weight snaps

- **WHEN** the cashier types "1.555" into a weight cart line's quantity input and commits
- **THEN** the line's weight becomes 1.56 kg (midpoints round away from zero)

#### Scenario: Typed two-decimal cart weight unchanged

- **WHEN** the cashier types "1.55" into a weight cart line's quantity input and commits
- **THEN** the line's weight is exactly 1.55 kg

#### Scenario: Persisted off-grid weight normalizes on restore

- **WHEN** a POS cart persisted with a weight line of 1.555 kg is restored
- **THEN** the restored line carries 1.56 kg

#### Scenario: Persisted sub-grid weight is dropped on restore

- **WHEN** a POS cart persisted with a weight line of 0.004 kg is restored
- **THEN** the line is dropped and the rest of the cart loads

#### Scenario: On-grid cart weight unchanged

- **WHEN** a weight cart line is edited to 1.5 kg
- **THEN** the line's weight is exactly 1.5 kg

### Requirement: Stock snapshot recorded on cart line

Each product cart line SHALL record the product's available store stock at the time it is added to the cart, so cart-line editing can enforce the limit without additional lookups.

#### Scenario: New line records the stock snapshot

- **WHEN** a unit product is added to the cart and the product has stock 5
- **THEN** the resulting cart line SHALL record a stock snapshot of 5

#### Scenario: Weight line records the stock snapshot

- **WHEN** a weight product is added to the cart and the product has stock 5 kg
- **THEN** the resulting cart line SHALL record a stock snapshot of 5

#### Scenario: Merge refreshes the stock snapshot

- **WHEN** a product already in the cart is added again
- **THEN** the line's stock snapshot SHALL be refreshed to the product's current stock

#### Scenario: Cart line without a stock snapshot cannot increase

- **WHEN** a cart line has no positive stock snapshot (e.g. legacy persisted cart where `Stock` is zero) and the cashier taps the `+` stepper
- **THEN** the quantity SHALL NOT increase, and the line SHALL refresh its snapshot when the product is added again

### Requirement: Weight products merge into a single cart line

Adding a weight product already present in the cart SHALL merge the added weight into the existing line instead of creating a new line, so the cart holds one line per weight product.

#### Scenario: Repeated weight adds merge

- **WHEN** a cashier adds 1 kg of a weight product and then adds 2 kg of the same product
- **THEN** the cart SHALL contain a single line for the product with a weight of 3 kg

#### Scenario: Merged weight clamped to available stock

- **WHEN** a cashier adds a weight such that the merged weight would exceed the product's stock
- **THEN** the merged weight SHALL be clamped to the product's stock

#### Scenario: New weight line clamped to available stock

- **WHEN** a cashier adds a weight product whose requested weight exceeds the product's stock (e.g. the top-sellers hotkey adds 1 kg to a product with 0.5 kg stock)
- **THEN** the resulting cart line SHALL be clamped to the product's stock

### Requirement: Weight-entry modal limited by available stock

The weight-entry modal SHALL limit the selectable weight to the available stock for the product, computed as the product's store stock minus the weight of the same product already present in the cart, and SHALL never be negative. It SHALL display the available stock, disable adding when out of stock, and reflect the "Sin Stock" badge. The modal's stepper SHALL clamp typed and button-entered weights at that available stock; an inline stock error SHALL remain only as a defensive path (available stock shrinking after render) that blocks the add.

#### Scenario: Available stock shown

- **WHEN** a cashier opens the weight-entry modal for a product with stock 5 kg
- **THEN** the modal SHALL display the available stock

#### Scenario: Stock already in cart is subtracted

- **WHEN** a weight product has stock 5 kg and 2 kg of that product are already in the cart
- **THEN** the maximum selectable weight SHALL be 3 kg

#### Scenario: Weight above stock is clamped at commit

- **WHEN** a cashier types a weight greater than the available stock (e.g. "6" with 5 kg available) and commits it
- **THEN** the committed weight SHALL be clamped to the available stock (5.0 kg), no inline error SHALL be shown, and the "Agregar al Carrito" button SHALL add the clamped weight

#### Scenario: Over-stock draft keeps the defensive error

- **WHEN** the draft weight exceeds the available stock because the stock shrank after render and the cashier presses "Agregar al Carrito"
- **THEN** the modal SHALL display an inline error message indicating the available stock, disable the button, and not add the item

#### Scenario: Out of stock badge

- **WHEN** a weight product has no remaining available stock
- **THEN** the modal SHALL show the "Sin Stock" badge and disable adding to the cart

#### Scenario: Stepper respects the stock limit

- **WHEN** a cashier taps the increment button and the current weight equals the available stock
- **THEN** the weight SHALL NOT increase beyond the available stock

### Requirement: Out-of-stock products not selectable from search results

The POS product search SHALL prevent selection of a product whose store stock (`ProductDto.Stock`) is zero or lower. Such a product SHALL NOT open the unit-product or weight-entry modal when clicked or selected via the keyboard. The search results SHALL remain visible and the user SHALL be shown a message indicating the product has no stock.

#### Scenario: Clicking an out-of-stock result is blocked

- **WHEN** a user searches a product that has stock `0` and clicks its search result
- **THEN** the product quantity modal SHALL NOT open
- **AND** a message SHALL be shown indicating the product has no stock

#### Scenario: Entering an out-of-stock result is blocked

- **WHEN** a user's highlighted search result is a product with stock `0` and they press Enter
- **THEN** the product quantity modal SHALL NOT open
- **AND** a message SHALL be shown indicating the product has no stock

#### Scenario: In-stock product is still selectable

- **WHEN** a user selects a product with stock greater than zero
- **THEN** the product quantity modal SHALL open as normal

### Requirement: POS stock guards reflect mutations from other tabs

The POS stock-aware guards SHALL also reflect stock mutations completed in other tabs of the same browser, not only mutations performed in the current tab, so quantity limits, cart-line caps, recorded stock snapshots, and out-of-stock blocking are never computed from stock that a sibling tab has already changed.

#### Scenario: Quantity limit refreshed after a sale in another tab

- **WHEN** a sale that reduces a product's stock completes in another tab of the same browser and the cashier opens the unit-product modal for that product afterwards
- **THEN** the maximum selectable quantity SHALL equal the post-sale available stock, not the value before the sale

#### Scenario: Out-of-stock blocking after a sale in another tab

- **WHEN** a sale reduces a searchable product's stock to zero in another tab of the same browser
- **THEN** the next time that product appears in the POS search results of the current tab it SHALL be blocked from selection as out-of-stock

### Verification checklist

- [ ] Dynamic quantity limit based on available stock — scenarios below stay green
- [ ] Inline stock validation — scenarios below stay green
- [ ] Stock state displayed in modal — scenarios below stay green
- [ ] Defensive validation on confirm — scenarios below stay green
- [ ] Quantity input selects its value on focus — scenarios below stay green
- [ ] Cart line quantity limited by available stock — scenarios below stay green
- [ ] Cart-line weight edits are step-valid — scenarios below stay green
- [ ] Stock snapshot recorded on cart line — scenarios below stay green
- [ ] Weight products merge into a single cart line — scenarios below stay green
- [ ] Weight-entry modal limited by available stock — scenarios below stay green
- [ ] Out-of-stock products not selectable from search results — scenarios below stay green
- [ ] POS stock guards reflect mutations from other tabs — scenarios below stay green

