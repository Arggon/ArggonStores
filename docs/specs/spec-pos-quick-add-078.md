---
spec_id: pos-quick-add-078
title: POS Quick Add
status: implemented
created: 2026-09-16
---

# Spec: POS Quick Add (pos-quick-add-078)

## Purpose

# pos-quick-add Specification

Defines the POS keyboard quick-add experience: number-shortcut product entry backed by top-selling products, plus keyboard-driven cart selection and removal. The behavior is owned by a dedicated service so layouts stay presentation-only.

## Design

Migrated verbatim from `openspec/specs/pos-quick-add/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`pos-quick-add` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Ctrl plus number adds a top-selling product to the cart
In the POS, pressing Ctrl combined with a digit from 1 through 9 SHALL add the corresponding top-selling product to the active cart. The mapping is positional: Ctrl+1 adds the first top-selling product, Ctrl+2 the second, and so on.

#### Scenario: Quick add of an indexed product
- **GIVEN** at least three top-selling products exist for the store
- **WHEN** the user presses Ctrl+3 in the POS layout
- **THEN** the third top-selling product is added to the cart with quantity 1

#### Scenario: Index beyond available products
- **WHEN** the user presses Ctrl+N where N exceeds the number of available top-selling products
- **THEN** the cart remains unchanged

### Requirement: Weight products use weight-based entry on quick add
When the quick-added product's unit type is weight-based, the system SHALL add it to the cart as a weight item; otherwise it SHALL be added as a unit-count item.

#### Scenario: Weight product quick add
- **WHEN** the targeted top-selling product is weight-sold
- **THEN** the cart receives the item as a weight entry

#### Scenario: Unit product quick add
- **WHEN** the targeted top-selling product is unit-sold
- **THEN** the cart receives the item with quantity 1 unit

### Requirement: Top-selling data is fetched once per session until refreshed
The quick-add flow SHALL avoid redundant API calls: if top-selling products have already been loaded, subsequent quick-add activations SHALL reuse the previously fetched list instead of requesting it again.

#### Scenario: First activation fetches, second reuses
- **GIVEN** the POS session has just started
- **WHEN** the user presses Ctrl+1 and then Ctrl+2
- **THEN** the top-selling endpoint is queried only once across both actions

### Requirement: Arrow keys navigate cart selection in the POS
Pressing the up or down arrow key in the POS SHALL move the cart's selected-item highlight one position up or down respectively without changing cart contents.

#### Scenario: Arrow down selects next item
- **GIVEN** the cart contains multiple items and none is last
- **WHEN** the user presses the down arrow
- **THEN** the selection moves to the following item

### Requirement: Delete removes the selected cart item
Pressing Delete in the POS SHALL remove the currently highlighted item from the cart.

#### Scenario: Selected item is removed
- **GIVEN** a cart item is selected
- **WHEN** the user presses Delete
- **THEN** that item is removed from the cart

### Verification checklist

- [ ] Ctrl plus number adds a top-selling product to the cart — scenarios below stay green
- [ ] Weight products use weight-based entry on quick add — scenarios below stay green
- [ ] Top-selling data is fetched once per session until refreshed — scenarios below stay green
- [ ] Arrow keys navigate cart selection in the POS — scenarios below stay green
- [ ] Delete removes the selected cart item — scenarios below stay green

