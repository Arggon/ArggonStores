---
spec_id: storefront-cart-sync-feedback-117
title: Storefront Cart Sync Feedback
status: implemented
created: 2026-09-16
---

# Spec: Storefront Cart Sync Feedback (storefront-cart-sync-feedback-117)

## Purpose

The storefront cart mutates optimistically; when the server later rejects a line (insufficient stock, invalid granularity) or a sync fails outright, a silent swallow would leave the customer's cart lying to them at checkout. This capability scopes how the storefront surfaces those rejections: non-blocking per-line inline feedback with recovery actions, a cart-level banner for failures without an applicable line, an in-progress sync indicator, and assistive-technology announcements. Invariants: rejections are classified by the server's structured error code (message text only as a legacy fallback); the conflict resolution itself (409 xmin handling, delta re-apply) is owned by `cart-upsert-optimistic-concurrency-024`; the granularity rules that trigger insufficient-stock/granularity rejections are owned by `server-cart-unit-type-095`.

## Synopsis

When the server rejects a cart line update or a synchronization (other than an auto-resolved 409), the affected cart line displays a non-blocking inline error naming the product and, when reported, the server-reported adjust-to quantity — `min(available stock, requested quantity)` per `controller-error-handling-038` (task-issue-32), the quantity the line can be set to so a retried upsert succeeds. A coded rejection is attributed to the cart line the server named in its `productId` metadata — the client upserts the whole cart, so the rejected line may differ from the line the buyer just mutated — falling back to the mutated line when the metadata is absent or unresolvable. Each inline error offers recovery actions — adjust to the server-reported quantity (falling back to locally captured stock only when the server reports none) or remove the line — and acting on one clears the error. Failures with no applicable line surface as a cart-level error banner whose retry action is disabled and ignored while a sync is in flight, with a 1.5-second cooldown after each attempt. A "Guardando…" status indicator tracks in-flight synchronizations and never replaces or duplicates the error banners. Line errors announce assertively (alert semantics), routine updates politely, and a successful upsert clears all line and cart errors.

## Acceptance criteria

### Requirement: Server sync rejections surface as per-line feedback
When the server rejects a cart line update or cart synchronization (other than a handled 409 conflict that is automatically resolved), the storefront cart SHALL display a non-blocking error message on the affected cart line instead of silently discarding the failure. The message SHALL identify the affected product and, when the server reports an available quantity, the adjust-to quantity the line can be set to (the server reports `min(available stock, requested quantity)`; the emission contract is owned by `controller-error-handling-038`). The client SHALL classify rejections by the server-provided structured error code; textual matching of the error message SHALL be used only as a legacy fallback when no structured code is present. The client SHALL attribute a coded rejection to the cart line identified by the server's `productId` metadata when that line exists locally, and SHALL fall back to the line the customer mutated when the metadata is absent or names an unknown product. When a rejection classified as insufficient stock reports both `requestedQuantity` and a positive `availableQuantity`, the message SHALL state the requested quantity alongside the remaining available quantity.

#### Scenario: Insufficient stock rejection
- **WHEN** the customer increases a line quantity and the server rejects the update with a structured `insufficient-stock` code because requested quantity exceeds available stock
- **THEN** the cart line displays an inline error indicating insufficient stock and the server-reported available quantity, and the rest of the cart remains usable

#### Scenario: Rejection names a line other than the mutated one
- **WHEN** the server rejects a cart upsert with a coded rejection whose `productId` metadata identifies a line different from the one the customer just mutated (e.g. a stale line whose stock shrank since it was persisted)
- **THEN** the inline error and its recovery actions attach to the rejected line, and no error is shown on the mutated line

#### Scenario: Insufficient stock message states requested and available quantities
- **WHEN** a rejection classified as `insufficient-stock` reports both `requestedQuantity` and a positive `availableQuantity`
- **THEN** the inline error message states the requested quantity and the remaining available quantity

#### Scenario: Rejection without server line attribution
- **WHEN** a server rejection carries no structured code, or its `productId` metadata is absent or does not match any line in the local cart
- **THEN** the error attaches to the line the customer mutated (or the cart-level banner when no line applies), unchanged from the legacy behavior

#### Scenario: Legacy rejection without structured code
- **WHEN** a server rejection carries no structured error code (legacy payload)
- **THEN** the client falls back to message-text classification and the inline error behavior is unchanged

#### Scenario: Generic sync failure
- **WHEN** a cart synchronization request fails with a transient or unexpected server error that is not automatically resolved
- **THEN** the affected line (or the cart when no single line applies) displays an inline error indicating the cart could not be saved, and the customer can retry

### Requirement: Inline errors offer recovery actions
Each per-line sync error SHALL offer at least one recovery action: accept the server-known quantity (when the server reports one) or remove the affected line. Acting on a recovery action SHALL clear the error state for that line. The adjust-to-available action SHALL use the quantity reported by the server in the rejection response when present — that value is the adjust-to quantity `min(available stock, requested quantity)` (task-issue-32), so setting the line to it makes the retried upsert succeed — falling back to locally captured stock only when the server reports none.

#### Scenario: Adjust to server-reported available stock
- **WHEN** a line shows an insufficient-stock error whose rejection reported 2 units available and the customer activates the "adjust" action
- **THEN** the line quantity is set to 2 (the server-reported value), the error is cleared, and the cart is synchronized


#### Scenario: Adjust falls back to locally captured stock
- **WHEN** a line shows an insufficient-stock error whose rejection did not report an available quantity and the customer activates the "adjust" action
- **THEN** the line quantity is set to the locally captured stock for that product

#### Scenario: Remove affected line
- **WHEN** a line shows a sync error and the customer activates the remove action on the error
- **THEN** the line is removed, the error is cleared, and the totals are updated

### Requirement: Sync errors do not block the cart
Per-line sync errors SHALL be presented as non-blocking inline banners; the customer SHALL be able to continue editing other lines while an error is visible.

#### Scenario: Other lines remain editable
- **WHEN** one line shows a sync error and the customer edits a different line
- **THEN** the edit is applied normally and the existing error remains visible until resolved or dismissed

### Requirement: Stock errors are announced with alert semantics
Sync errors affecting a cart line SHALL be announced assertively to assistive technology (alert semantics), while routine quantity changes remain polite announcements. The live region SHALL announce a new or changed error even when the total error count is unchanged, and SHALL NOT announce a quantity update when the announcement-relevant content did not change.

#### Scenario: Error announcement
- **WHEN** a sync error appears on a cart line
- **THEN** the error is announced by the cart's live region with alert semantics

#### Scenario: Error replaced without count change
- **WHEN** an error on one line is replaced by a different error and the total error count stays the same
- **THEN** the new error is announced by the live region

#### Scenario: No spurious quantity announcement
- **WHEN** a cart state change does not affect the announced content (e.g. a quantity edit that does not change the line count and raises no error)
- **THEN** the live region does not announce a quantity update

### Requirement: Cart sync shows in-progress status
The storefront cart aside SHALL display a sync status indicator while a cart server synchronization is in flight (e.g. "Guardando…" with a subtle busy affordance), driven by sync-in-progress state exposed by the storefront cart state. The indicator SHALL NOT replace or duplicate the existing error banners and recovery actions; it covers only the in-progress state.

#### Scenario: Sync starts after a cart change
- **WHEN** a cart change triggers a server synchronization
- **THEN** the cart aside shows the in-progress sync indicator until the synchronization completes or fails

#### Scenario: Sync completes successfully
- **WHEN** the server synchronization completes without error
- **THEN** the in-progress indicator is removed and the cart shows no warning state

#### Scenario: Sync fails
- **WHEN** the server synchronization fails
- **THEN** the in-progress indicator is removed and the existing error banner behavior (cart-level or per-line) is shown unchanged

#### Scenario: Sync status is announced politely
- **WHEN** the sync status indicator appears or disappears
- **THEN** the state change is conveyed through polite status semantics (e.g. `role="status"`/`aria-live="polite"`), without interrupting assistive technology users

### Requirement: Cart-level retry action is unavailable during in-flight sync
The cart-level error banner's retry action (`cart-retry-sync`) SHALL be disabled while a cart synchronization is in flight (`IStorefrontCartState.IsSyncing` is true), and the retry handler SHALL ignore activation attempts received while a sync is in flight, so that repeated activation cannot enqueue duplicate synchronization requests.

#### Scenario: Button disabled while sync is in flight
- **WHEN** the cart-level error banner is visible and the customer activates the retry action while `IsSyncing` is true
- **THEN** the retry button is rendered in a disabled state and no additional synchronization request is enqueued

#### Scenario: Activation guard prevents duplicate syncs when disabled state is bypassed
- **WHEN** the retry handler is invoked while a synchronization is already in flight (for example, via script or manipulated markup)
- **THEN** the handler returns without enqueuing a new synchronization request

#### Scenario: Visual disabled state matches existing patterns
- **WHEN** a synchronization is in flight
- **THEN** the retry button is visually presented as disabled using the same disabled styling pattern used by the checkout action in the same component

### Requirement: Short cooldown after sync completion
The retry action SHALL ignore activation attempts received within a short cooldown window (approximately 1.5 seconds) measured from the last retry attempt, so accidental double-clicks do not fire a second synchronization request. After the cooldown elapses, the retry action SHALL be available again.

#### Scenario: Immediate re-click after sync completion is ignored
- **WHEN** a cart-level synchronization attempt completes and the customer activates the retry action within the cooldown window of the last attempt
- **THEN** no additional synchronization request is enqueued and the error banner remains with the retry action available

#### Scenario: Retry available after cooldown
- **WHEN** the cooldown window has elapsed since sync completion and the customer activates the retry action
- **THEN** a new synchronization request is enqueued normally

### Verification checklist

- [ ] Server sync rejections surface as per-line feedback — scenarios below stay green
- [ ] Inline errors offer recovery actions — scenarios below stay green
- [ ] Sync errors do not block the cart — scenarios below stay green
- [ ] Stock errors are announced with alert semantics — scenarios below stay green
- [ ] Cart sync shows in-progress status — scenarios below stay green
- [ ] Cart-level retry action is unavailable during in-flight sync — scenarios below stay green
- [ ] Short cooldown after sync completion — scenarios below stay green

