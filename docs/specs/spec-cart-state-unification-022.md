---
spec_id: cart-state-unification-022
title: Cart State Unification
status: implemented
created: 2026-09-16
---

# Spec: Cart State Unification (cart-state-unification-022)

## Purpose

Unify the two independent client-side cart implementations (POS and Storefront) in the Blazor WASM frontend under a shared cart model, common state container base class, and unified localStorage persistence mechanism. This eliminates DRY violations, fixes broken storefront localStorage persistence, and establishes a consistent pattern for cart state management. Scope: client-side cart state only — server-side cart writes are owned by `cart-upsert-optimistic-concurrency-024`, server cart line contracts by `server-cart-unit-type-095`, per-store cart scoping by `store-isolation-109`.

## Synopsis

POS and storefront carts share one `CartItem` model from `ArggonStores.Shared` and one generic state container base providing `OnChange` notification, gated mutations, and lifecycle disposal. Both contexts persist to localStorage through the `LocalStorage` ES module wrapper under their own keys (`pos_cart`, `storefront_cart_{Subdomain}`), restoring on initialization idempotently. The storefront cart synchronizes each mutation with the server cart, tracking the server cart identity, retrying a failed empty-cart delete, and resolving server version conflicts intent-aware (additive re-apply for adds, absolute payload for update/remove/clear) with exactly one retry. Storefront quantities are intentionally not clamped client-side — overselling is prevented server-side at cart upsert (`cart-upsert-optimistic-concurrency-024`) and at order fulfillment (`order-paid-stock-validation-067`).

## Acceptance criteria

### Requirement: Shared cart model
The system SHALL provide a single `CartItem` model in `ArggonStores.Shared` used by both POS and Storefront cart implementations. The model SHALL include `ProductId`, `ProductName`, `UnitType`, `UnitPrice`, `TaxRate`, `Quantity`, `Weight`, `LineTotal`, and `Stock` fields. Both POS and Storefront contexts SHALL operate on this shared model.

#### Scenario: POS adds a product to cart
- **WHEN** a POS user adds a product to the cart
- **THEN** the cart stores the product using the shared `CartItem` model from `ArggonStores.Shared`

#### Scenario: Storefront adds a product to cart
- **WHEN** a storefront visitor adds a product to the cart
- **THEN** the cart stores the product using the shared `CartItem` model from `ArggonStores.Shared`

#### Scenario: Shared model contains all required fields
- **WHEN** a `CartItem` is created for either POS or Storefront
- **THEN** the model SHALL have `ProductId`, `ProductName`, `UnitType`, `UnitPrice`, `TaxRate`, `Quantity`, `Weight`, `LineTotal`, and `Stock` fields available

### Requirement: Common state container base
The system SHALL provide a generic abstract state container base class that both POS and Storefront cart state implementations inherit from. The base class SHALL provide the `OnChange` event notification mechanism, `InitializeAsync()` lifecycle, and `IDisposable` subscription management pattern.

#### Scenario: POS cart notifies subscribers on mutation
- **WHEN** the POS cart state is mutated (add, remove, update)
- **THEN** the `OnChange` event fires and all subscribed components re-render

#### Scenario: Storefront cart notifies subscribers on mutation
- **WHEN** the storefront cart state is mutated (add, remove, update)
- **THEN** the `OnChange` event fires and all subscribed components re-render

#### Scenario: Components can subscribe and unsubscribe
- **WHEN** a component subscribes to `OnChange` in `OnInitialized`
- **THEN** the component SHALL receive notifications on state changes
- **AND** the component SHALL unsubscribe in `Dispose` to prevent memory leaks

### Requirement: Unified localStorage persistence mechanism
Both POS and Storefront cart states SHALL persist to localStorage using the existing `LocalStorage` static class (ES module pattern with `SemaphoreSlim` guard). No cart implementation SHALL use global JS objects or the broken `localStorageHelper` pattern. Each context SHALL use its own storage key prefix (`pos_cart` for POS, `storefront_cart_{Subdomain}` for Storefront).

#### Scenario: POS cart persists to localStorage
- **WHEN** the POS cart state changes
- **THEN** the cart serializes to JSON and writes to localStorage under key `pos_cart` via the `LocalStorage` ES module

#### Scenario: Storefront cart persists to localStorage
- **WHEN** the storefront cart state changes
- **THEN** the cart serializes to JSON and writes to localStorage under key `storefront_cart_{Subdomain}` via the `LocalStorage` ES module

#### Scenario: POS cart restores on initialization
- **WHEN** the POS application starts
- **THEN** `CartState.InitializeAsync()` reads `pos_cart` from localStorage and restores the cart items

#### Scenario: Storefront cart restores on initialization
- **WHEN** the Storefront page initializes
- **THEN** `StorefrontCartState.InitializeAsync()` reads `storefront_cart_{Subdomain}` from localStorage and restores the cart items

#### Scenario: No cart uses global JS localStorage objects
- **WHEN** any cart persistence operation executes
- **THEN** it SHALL use the `LocalStorage` static class (ES module import) and NOT reference any global `localStorageHelper` or other global JS object

### Requirement: POS cart retains all existing features
The `PosCartState` implementation SHALL preserve all existing `CartState` behavior: `SelectedIndex` for keyboard-driven selection, `SelectNext`/`SelectPrevious` navigation, `RemoveSelected`, stock clamping (quantity capped at available stock), weight merge for weighable products, and tax/subtotal/total calculation methods.

#### Scenario: POS keyboard navigation preserved
- **WHEN** a POS user presses the keyboard shortcut to select next/previous cart item
- **THEN** `SelectedIndex` updates accordingly and the UI highlights the selected row

#### Scenario: POS stock clamping preserved
- **WHEN** a product is added to the POS cart with quantity exceeding available stock
- **THEN** the quantity is capped at the available stock value

#### Scenario: POS tax calculation preserved
- **WHEN** the POS cart displays totals
- **THEN** `GetSubTotal()`, `GetTaxTotal()`, and `GetTotal()` return correct values using the same rounding logic (`MidpointRounding.AwayFromZero`, 2 decimals)

### Requirement: Storefront cart server sync preserved
The `StorefrontCartState` implementation SHALL maintain the existing server synchronization behavior: calling `StorefrontService.CreateOrUpdateCartAsync` after each cart mutation, and `StorefrontService.DeleteCartAsync` when the cart is emptied. The `currentCartId` tracking for server-side cart identity SHALL be preserved. When the server delete of an emptied cart fails, the server cart identity SHALL be retained and the delete SHALL be re-attempted on the next synchronization that observes an empty cart; the identity SHALL be released only after a confirmed delete outcome (successful delete, or a definitive not-found response indicating the cart no longer exists). A failed delete SHALL NOT orphan the server cart by discarding its identity.

#### Scenario: Storefront cart syncs with server on add
- **WHEN** a storefront visitor adds a product to the cart
- **THEN** the cart calls `StorefrontService.CreateOrUpdateCartAsync` with the updated cart items

#### Scenario: Storefront cart deletes server cart when emptied
- **WHEN** the storefront cart becomes empty after removing the last item
- **THEN** the cart calls `StorefrontService.DeleteCartAsync` with the `currentCartId`

#### Scenario: Storefront cart preserves server cart identity
- **WHEN** the storefront cart is created or updated on the server
- **THEN** the `currentCartId` from the server response is stored and used for subsequent updates

#### Scenario: Failed delete retains the server cart identity
- **WHEN** the server delete of an emptied cart fails
- **THEN** the server cart identity is retained and the cart remains usable for a later retry

#### Scenario: Delete is retried on the next empty-cart sync
- **WHEN** a previous empty-cart delete failed and a later synchronization observes an empty cart
- **THEN** the delete is re-attempted with the retained identity

#### Scenario: Identity is released only after a confirmed delete outcome
- **WHEN** the server delete succeeds, or the delete attempt responds that the cart no longer exists (not found)
- **THEN** the server cart identity is cleared

#### Scenario: Adding after a failed delete reuses the same server cart
- **WHEN** a visitor adds an item after a failed empty-cart delete
- **THEN** the existing server cart is updated by its identity instead of creating a new orphaned server cart

### Requirement: Storefront cart uses shared localStorage wrapper
The storefront SHALL use the existing `LocalStorage` static class (ES module pattern) for all localStorage operations, replacing the broken `localStorageHelper` global JS calls. The dead `<script src="js/localStorage.js">` reference in `index.html` SHALL be removed.

#### Scenario: Broken localStorageHelper references removed
- **WHEN** the storefront cart persists or restores from localStorage
- **THEN** it uses `LocalStorage.GetItemAsStringAsync` / `LocalStorage.SetItemAsync` / `LocalStorage.RemoveItemAsync` and NOT `localStorageHelper.getItem` / `localStorageHelper.setItem` / `localStorageHelper.removeItem`

#### Scenario: Dead script tag removed from index.html
- **WHEN** the application loads `index.html`
- **THEN** there is no `<script src="js/localStorage.js">` tag (the file does not exist)

### Requirement: DI registration for storefront cart
The `StorefrontCartState` SHALL be registered as a scoped service via dependency injection (`AddScoped<IStorefrontCartState, StorefrontCartState>()`). The Storefront page SHALL inject `IStorefrontCartState` instead of managing cart state inline.

#### Scenario: Storefront cart state is DI-registered
- **WHEN** the Blazor application starts
- **THEN** `IStorefrontCartState` is registered as a scoped service in the DI container

#### Scenario: Storefront page injects cart state
- **WHEN** the `Storefront.razor` component initializes
- **THEN** it injects `IStorefrontCartState` and uses it for all cart operations instead of inline fields

### Requirement: Storefront cart initialization is idempotent
`StorefrontCartState` initialization SHALL be idempotent: initializing the storefront cart any number of times (including from different components on the same cart instance) SHALL produce the cart contents exactly as stored, without duplicating lines.

#### Scenario: Two components initialize the same cart instance
- **WHEN** the storefront page and the storefront catalog both trigger cart initialization on the same cart instance
- **THEN** the cart contains each stored line exactly once, matching browser storage

#### Scenario: Initialization runs while a mutation is in progress
- **WHEN** cart initialization runs while another cart mutation is in progress
- **THEN** the initialization waits and applies after the in-flight mutation completes, and the resulting cart is consistent with storage

### Requirement: Storefront cart sync resolves version conflicts against the server
When the storefront server reports that the cart was modified by another operation during synchronization (version conflict), the storefront cart SHALL refresh from the server's authoritative cart state and resolve the conflict according to the intent of the visitor's pending mutation, retrying the synchronization once. For an additive mutation (`AddItem`), the visitor's added quantity SHALL be re-applied on top of the refreshed server state so concurrent additions are preserved. For an absolute-intent mutation (`UpdateQuantity`, `RemoveItem`, or `ClearCart`), the visitor's absolute local cart state SHALL be used as the retried payload instead of being re-applied additively on the server state, so the conflict round SHALL NOT over-count a quantity or resurrect a removed line. If the retry conflicts again, the server's current cart state SHALL be adopted and shown. The visitor SHALL never be left with duplicate or ghost cart lines as a result of a conflict.

#### Scenario: Conflict during cart update
- **WHEN** a cart synchronization fails with a version-conflict response from the server while the pending mutation is a quantity update or a line removal
- **THEN** the cart refreshes its server state, adopts the visitor's absolute intended cart state as the retried payload, and retries the synchronization once

#### Scenario: Conflict during add preserves concurrent additions
- **WHEN** a cart synchronization fails with a version-conflict response while the pending mutation is an `AddItem`, and the refreshed server cart concurrently contains the same product or other products
- **THEN** the resolved cart contains the server's lines plus the visitor's added quantity applied once, without doubling the local line

#### Scenario: Absolute-intent mutation does not resurrect a removed line
- **WHEN** a version conflict occurs while the pending mutation removed a cart line and the refreshed server state still contains that line
- **THEN** the retried payload does not contain the removed line and the server cart no longer shows it after the retry

#### Scenario: Absolute-intent mutation does not over-count quantity
- **WHEN** a version conflict occurs while the pending mutation set a product's quantity and the refreshed server state holds a different quantity for that product
- **THEN** the retried payload carries the visitor's intended quantity exactly once, not the sum of both

#### Scenario: Conflict persists after retry
- **WHEN** the retried synchronization conflicts again
- **THEN** the cart adopts the server's current state and the displayed cart matches the server

#### Scenario: No duplicate lines after a conflict
- **WHEN** a version conflict is resolved by any of the above paths
- **THEN** the cart contains no duplicate or ghost lines and the server cart identity remains consistent with the server's response

### Requirement: Storefront cart quantity is intentionally not clamped client-side
The storefront cart (`StorefrontCartState`) SHALL NOT clamp quantities to available stock on the client. Overselling prevention SHALL be enforced server-side: cart item quantities SHALL be validated against available stock when the cart is upserted (owned by `cart-upsert-optimistic-concurrency-024`), and again at order fulfillment (owned by `order-paid-stock-validation-067`), so that a quantity in the client cart exceeding stock cannot produce an unfulfillable order.

#### Scenario: Client cart allows a quantity above stock
- **WHEN** the storefront cart holds a quantity greater than the product's available stock
- **THEN** the cart accepts and displays the quantity without client-side clamping

#### Scenario: Server rejects a cart quantity above stock
- **WHEN** the cart is synced to the server with an item quantity greater than available stock
- **THEN** the upsert is rejected with an insufficient-stock validation error as specified by `cart-upsert-optimistic-concurrency-024`, and the client surfaces the line error with the server-reported available quantity

#### Scenario: Server prevents fulfillment above stock
- **WHEN** an order is fulfilled with an item quantity greater than available stock
- **THEN** the fulfillment fails with an insufficient-stock error and stock is not decremented, as specified by `order-paid-stock-validation-067`

### Verification checklist

- [ ] Shared cart model — scenarios below stay green
- [ ] Common state container base — scenarios below stay green
- [ ] Unified localStorage persistence mechanism — scenarios below stay green
- [ ] POS cart retains all existing features — scenarios below stay green
- [ ] Storefront cart server sync preserved — scenarios below stay green
- [ ] Storefront cart uses shared localStorage wrapper — scenarios below stay green
- [ ] DI registration for storefront cart — scenarios below stay green
- [ ] Storefront cart initialization is idempotent — scenarios below stay green
- [ ] Storefront cart sync resolves version conflicts against the server — scenarios below stay green
- [ ] Storefront cart quantity is intentionally not clamped client-side — scenarios below stay green

