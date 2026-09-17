---
spec_id: pos-quick-add-078
title: POS Quick Add
status: implemented
created: 2026-09-16
---

# Spec: POS Quick Add (pos-quick-add-078)

## Purpose

Define the POS keyboard quick-add experience: number-shortcut product entry backed by
top-selling products, plus keyboard-driven cart selection and removal. The behavior is
owned by a dedicated service (`PosQuickAddService`) so layouts stay presentation-only.
Invariant: a keyboard shortcut must never throw into the renderer — every failure is
logged and swallowed, leaving the cart unchanged.

*Migrated verbatim from `openspec/specs/pos-quick-add/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); synopsis and error paths rewritten
per ADR-0001 (task-refactor-specs-w07-pos-core).*

## Synopsis

Pressing Ctrl plus a digit from 1 through 9 in the POS layout adds the positionally
mapped top-selling product to the active cart (Ctrl+1 the first, Ctrl+9 the ninth);
weight-sold products are added as a weight entry and unit products with quantity 1.
The top-selling list is fetched at most once while the session lives: a successful
fetch is cached in the service, and concurrent triggers share one in-flight request.
Up and down arrow keys move the cart's selected-item highlight without changing cart
contents, and Delete removes the highlighted item. The POS layout binds these keys
through `KeyboardShortcutService` and delegates every action to the quick-add service;
all service failures are logged, never thrown.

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

#### Scenario: Index outside the supported range
- **WHEN** the user presses Ctrl+0 (or any combination the service maps outside 1–9)
- **THEN** the request is ignored and the cart remains unchanged

### Requirement: Weight products use weight-based entry on quick add
When the quick-added product's unit type is weight-based, the system SHALL add it to the cart as a weight item (1 kg default); otherwise it SHALL be added as a unit-count item with quantity 1.

#### Scenario: Weight product quick add
- **WHEN** the targeted top-selling product is weight-sold
- **THEN** the cart receives the item as a weight entry of 1 kg

#### Scenario: Unit product quick add
- **WHEN** the targeted top-selling product is unit-sold
- **THEN** the cart receives the item with quantity 1 unit

### Requirement: Top-selling data is fetched once per session until refreshed
The quick-add flow SHALL avoid redundant API calls: after a successful fetch, the top-selling list is cached for the rest of the session and subsequent quick-add activations reuse it. Concurrent activations while the first fetch is in flight SHALL share that single request. A failed fetch SHALL NOT be cached: the next activation retries.

#### Scenario: First activation fetches, second reuses
- **GIVEN** the POS session has just started
- **WHEN** the user presses Ctrl+1 and then Ctrl+2
- **THEN** the top-selling endpoint is queried only once across both actions

#### Scenario: Concurrent activations share one request
- **WHEN** two quick-add triggers fire while the top-selling fetch is still in flight
- **THEN** only one endpoint request is issued and both triggers consume its result

#### Scenario: Fetch failure does not poison the cache
- **WHEN** the top-selling request fails
- **THEN** the failure is logged as a warning, the activation is a no-op, and the next activation issues a fresh request

### Requirement: Arrow keys navigate cart selection in the POS
Pressing the up or down arrow key in the POS SHALL move the cart's selected-item highlight one position up or down respectively without changing cart contents.

#### Scenario: Arrow down selects next item
- **GIVEN** the cart contains multiple items and none is last
- **WHEN** the user presses the down arrow
- **THEN** the selection moves to the following item

#### Scenario: Selection clamps at the boundaries
- **WHEN** the user presses the down arrow on the last item or the up arrow while nothing is selected
- **THEN** the selection stays within the valid range (-1 through the last index) and no error occurs

### Requirement: Delete removes the selected cart item
Pressing Delete in the POS SHALL remove the currently highlighted item from the cart.

#### Scenario: Selected item is removed
- **GIVEN** a cart item is selected
- **WHEN** the user presses Delete
- **THEN** that item is removed from the cart

#### Scenario: Delete with nothing selected
- **WHEN** the user presses Delete while no cart item is selected
- **THEN** the cart is unchanged

#### Scenario: Quick-add mutation fails without throwing
- **WHEN** a cart mutation behind a shortcut fails (for example a cart persistence error)
- **THEN** the failure is logged through the application logger, no exception reaches the renderer, and the cart reflects only the mutations that succeeded

### Verification checklist

- [ ] Ctrl plus number adds a top-selling product to the cart — scenarios below stay green
- [ ] Weight products use weight-based entry on quick add — scenarios below stay green
- [ ] Top-selling data is fetched once per session until refreshed — scenarios below stay green
- [ ] Arrow keys navigate cart selection in the POS — scenarios below stay green
- [ ] Delete removes the selected cart item — scenarios below stay green
