---
spec_id: cart-mutation-serialization-020
title: Cart Mutation Serialization
status: implemented
created: 2026-09-16
---

# Spec: Cart Mutation Serialization (cart-mutation-serialization-020)

## Purpose

Guarantee the data integrity of client-side cart mutations (POS and storefront) by making each mutation sequence — read, modify, persist, notify — an atomic unit. Rapid or concurrent entry paths (barcode scan, keyboard quick-add, modal confirmation, button click) can never interleave partial state, produce duplicate cart lines, lose quantity updates, or persist stale snapshots.

Scope: this spec owns the client-side mutation serialization layer only (the `SemaphoreSlim` mutation gate in the shared cart state container). Server-side cart writes are owned by `cart-upsert-optimistic-concurrency-024`; server cart line contracts by `server-cart-unit-type-095`; per-store scoping of storage keys by `store-isolation-109`.

## Synopsis

Every client-side cart mutation runs inside a single-flight mutation gate: while one mutation sequence is in progress, any other mutating operation on the same cart waits instead of interleaving. Repeated additions of the same product merge into exactly one cart line (per unit type), accumulating quantity or weight under the existing stock-cap rules. After concurrent mutations settle, the persisted cart (localStorage per context, server cart for the storefront) reflects every mutation exactly once — no lost writes, no stale snapshot overwriting a newer one. Cart operations issued from modal confirmations are fully processed before the confirmation flow completes, and their failures surface through the application's standard error handling.

## Acceptance criteria

### Requirement: Cart mutations execute one at a time
The cart state container SHALL execute each cart mutation sequence (read, modify, persist, notify) as an atomic unit. While one mutation sequence is in progress, any other mutating operation on the same cart (add, remove, quantity update, clear, hydration) SHALL wait until the in-flight sequence completes before reading or modifying cart state. This applies to both the POS cart and the storefront cart, and to mutations arriving from any entry path (barcode scan, keyboard quick-add, modal confirmation, button click).

#### Scenario: Add arrives while persistence is in flight
- **WHEN** a POS user adds a product and the cart is still persisting the previous mutation
- **THEN** the new add waits, reads the fully updated cart state, and applies on top of it

#### Scenario: Storefront add arrives while server sync is in flight
- **WHEN** a storefront visitor adds a product while the cart is still synchronizing the previous mutation with the server
- **THEN** the new add waits and the local persist, server sync, and server cart identity tracking run as one ordered sequence

#### Scenario: Two entry paths add at the same time
- **WHEN** a barcode scan and a keyboard quick-add resolve for the same or different products around the same time
- **THEN** the resulting mutations are applied in a definite order with no interleaved partial state

### Requirement: Repeated adds merge into a single cart line
Repeated additions of the same product SHALL result in exactly one cart line per product (per unit type), with quantities accumulated and clamped by the existing stock rules. No duplicate lines SHALL be created regardless of how rapidly additions arrive or from which entry path.

#### Scenario: Rapid repeated adds of the same unit product
- **WHEN** the same unit product is added twice or more in quick succession
- **THEN** the cart contains exactly one line for that product whose quantity equals the sum of the additions, capped by available stock

#### Scenario: Rapid repeated adds of the same weight product
- **WHEN** the same weighable product is added twice or more in quick succession
- **THEN** the cart contains exactly one weight line whose weight is the accumulated total, clamped by available stock

#### Scenario: Same product added from different entry paths
- **WHEN** the same product is added from a barcode scan and from a modal confirmation at nearly the same time
- **THEN** the cart contains exactly one merged line with both additions accounted for

### Requirement: Persistence matches the final mutation state
After concurrent cart mutations settle, the stored cart (browser storage for both contexts, server cart for the storefront) SHALL reflect every mutation exactly once. No mutation SHALL be lost, and no stale snapshot of the cart SHALL overwrite a newer one.

#### Scenario: Rapid adds produce a correct stored cart
- **WHEN** two or more adds for the same product complete after being processed one at a time
- **THEN** the stored cart contains the single merged line with the final accumulated quantity

#### Scenario: Mutation followed by clear
- **WHEN** an add completes and a clear is issued immediately afterwards
- **THEN** the stored cart ends up empty and no later write resurrects the removed items

### Requirement: Confirmed cart operations are reliably processed
Cart operations issued from confirmation handlers (weight entry and unit product modals) SHALL be fully processed by the cart before the confirmation flow completes. Failures of these operations SHALL surface through the application's standard error handling instead of being silently discarded.

#### Scenario: Confirm adds the product to the cart
- **WHEN** the user confirms a weight or unit product modal
- **THEN** the product is added to the cart and the cart UI reflects the new line

#### Scenario: Confirmed operation fails
- **WHEN** the add triggered by a modal confirmation fails (for example, storage or network failure)
- **THEN** the failure is reported through the application's standard error handling rather than disappearing silently

### Verification checklist

- [ ] Cart mutations execute one at a time — scenarios below stay green
- [ ] Repeated adds merge into a single cart line — scenarios below stay green
- [ ] Persistence matches the final mutation state — scenarios below stay green
- [ ] Confirmed cart operations are reliably processed — scenarios below stay green

