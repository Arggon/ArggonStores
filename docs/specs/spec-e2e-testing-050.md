---
spec_id: e2e-testing-050
title: E2E Testing
status: implemented
created: 2026-09-16
---

# Spec: E2E Testing (e2e-testing-050)

## Purpose

Unit, integration, and component tests cannot prove that the deployed wiring works: Aspire orchestration, cross-origin Blazor WASM → API calls, real PostgreSQL, and SignalR WebSocket transport only fail when the whole stack runs. This spec scopes the browser E2E layer: a Playwright for .NET suite (`tests/ArggonStores.E2E.Tests`) boots the full stack through Aspire test hosting and drives the two revenue-critical journeys (POS cash sale, storefront catalog → cart) plus the SignalR order push. It runs in its own CI job so multi-minute browser runs never gate on, or are gated by, the coverage job. bUnit-level element-selection and stability rules are owned by `spec_id` test-suite-determinism-129; coverage thresholds are owned by `spec_id` coverage-gating-040.

*Provenance: migrated from `openspec/specs/e2e-testing/spec.md` during the OpenSpec → ArggonManager governance migration (2026-09-16).*

## Synopsis

The E2E suite SHALL start PostgreSQL, the API, and the Blazor WASM POS via `DistributedApplicationTestingBuilder` over the real AppHost — no manually started app, no Azure resources — and drive them with Chromium through Playwright for .NET. A signed-in manager SHALL complete a cash sale by scanning a seeded barcode (`7891234567890`) and paying in cash, and a visitor SHALL search the seeded `principal` storefront catalog and add products to the cart. The suite SHALL verify that a new order reaches the POS pending-orders sidebar over a real WebSocket SignalR connection. In CI it SHALL run as a dedicated job on a Linux Docker runner, separate from the coverage gate, with CI-lengthened timeouts and trace artifacts uploaded on failure. Selectors SHALL target stable `data-testid` attributes on login and storefront surfaces, and the journeys SHALL rely only on deterministic seed data, never a live payment provider.

## Acceptance criteria

### Requirement: Full-stack browser E2E suite

The E2E suite SHALL launch the complete ArggonStores stack (PostgreSQL, API, Blazor WASM POS) under test through Aspire test hosting and drive it with a real browser through Playwright for .NET, so the suite can run without any manually started application.

#### Scenario: Suite boots the stack on demand

- **WHEN** the E2E test suite starts
- **THEN** the full stack starts under test hosting (database, API, and Blazor WASM POS)
- **AND** no application needs to be running manually beforehand

#### Scenario: Browser reaches the POS

- **WHEN** the suite opens the POS endpoint
- **THEN** the POS page loads and is interactive in a real Chromium browser

#### Scenario: Real database is used

- **WHEN** an E2E test performs an operation that reads or writes data
- **THEN** the operation executes against a real PostgreSQL instance started by the test hosting

#### Scenario: No Azure resources are provisioned

- **WHEN** the E2E suite runs
- **THEN** it never provisions or contacts Azure infrastructure
- **AND** the AppHost local container behavior is preserved

#### Scenario: Accessing the fixture before the stack is healthy fails immediately

- **WHEN** a test reads `App` or `PosBaseUrl` before the fixture finished starting the stack
- **THEN** an `InvalidOperationException` is thrown instead of a null dereference deep inside a test
- **AND** if the stack does not become healthy within the configured timeout, the fixture start fails and the run stops with that error

### Requirement: POS purchase journey

A logged-in manager SHALL be able to complete a cash sale from the POS through the browser: sign in with the seeded admin credentials, add a product by its seeded barcode, and complete the checkout.

#### Scenario: Scan barcode adds product to cart

- **WHEN** an authenticated manager triggers a barcode scan for a seeded product code (e.g. `7891234567890`)
- **THEN** the product is added to the POS cart

#### Scenario: Cash sale completes

- **WHEN** the manager pays the cart in cash through the POS checkout
- **THEN** the sale completes successfully
- **AND** the order is persisted

### Requirement: Storefront catalog journey

A visitor SHALL be able to browse the seeded store `principal` catalog, search for products, and add them to the cart through the browser.

#### Scenario: Search and add to cart

- **WHEN** a visitor opens the storefront for `principal` and searches for a product
- **THEN** matching products are shown
- **AND** the visitor can add a product to the cart

#### Scenario: Cart reflects added products

- **WHEN** a visitor adds products to the storefront cart
- **THEN** the cart shows the added products with their quantities

### Requirement: SignalR order push over WebSocket

The E2E suite SHALL verify that order updates reach the POS pending-orders sidebar over a real WebSocket connection, covering the SignalR transport that unit/integration tests do not exercise.

#### Scenario: New order appears in pending-orders sidebar

- **WHEN** an order is created while the POS pending-orders sidebar is connected
- **THEN** the sidebar reflects the new order over a WebSocket connection

### Requirement: Isolated CI execution

E2E tests SHALL run in a dedicated CI job that is separate from the job enforcing the Domain/Application coverage gates, and the coverage gates SHALL remain unchanged.

#### Scenario: E2E runs in a separate job

- **WHEN** CI runs the E2E suite
- **THEN** it executes in its own job on a Linux runner with Docker available

#### Scenario: Coverage gates unchanged

- **WHEN** the coverage-gating job runs
- **THEN** it continues to enforce Domain ≥70% and Application ≥50% and does not include E2E tests in coverage measurement

### Requirement: CI-aware reliability

The E2E suite SHALL remain reliable on slower CI runners: startup and wait timeouts SHALL be longer in CI than locally, and failed runs SHALL produce browser traces for diagnosis.

#### Scenario: Longer timeouts in CI

- **WHEN** the suite runs under a CI environment
- **THEN** resource and browser timeouts are longer than the local defaults

#### Scenario: Traces on failure

- **WHEN** an E2E test fails in CI
- **THEN** a browser trace is produced and uploaded as a CI artifact for diagnosis

### Requirement: Stable selectors for browser automation

The application SHALL expose stable `data-testid` attributes on the login form and storefront surfaces that E2E tests interact with, so selectors do not depend on layout, text, or placeholder.

#### Scenario: Login has stable selectors

- **WHEN** an E2E test signs in
- **THEN** it locates the username, password, and submit elements by stable `data-testid` attributes

#### Scenario: Storefront has stable selectors

- **WHEN** an E2E test browses the storefront
- **THEN** it locates the search input, product cards, add-to-cart controls, and the cart drawer's checkout trigger (`checkout-open`) by stable `data-testid` attributes

### Requirement: Deterministic seed data

E2E tests SHALL run against deterministic seeded data — the `principal` store and products with fixed barcodes — and SHALL not depend on external payment providers.

#### Scenario: Seeded products are available

- **WHEN** an E2E test scans or searches a seeded product
- **THEN** the product exists in the seeded store with its deterministic code

#### Scenario: No external payment dependency

- **WHEN** the E2E suite runs
- **THEN** it does not require a live external payment provider for the covered journeys

### Verification checklist

- [ ] Full-stack browser E2E suite — scenarios below stay green
- [ ] POS purchase journey — scenarios below stay green
- [ ] Storefront catalog journey — scenarios below stay green
- [ ] SignalR order push over WebSocket — scenarios below stay green
- [ ] Isolated CI execution — scenarios below stay green
- [ ] CI-aware reliability — scenarios below stay green
- [ ] Stable selectors for browser automation — scenarios below stay green
- [ ] Deterministic seed data — scenarios below stay green

