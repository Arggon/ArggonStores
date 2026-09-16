---
spec_id: ui-page-redesign-137
title: UI Page Redesign
status: implemented
created: 2026-09-16
---

# Spec: UI Page Redesign (ui-page-redesign-137)

## Purpose

# Page Redesign

Redesign all 14 pages to premium dark quality. Fix 4 generic pages (Login, NotFound, StartSelling, CreateStore), improve 6 pages with density and hardcoded-color issues (Inventory, SalesHistory, Orders, Receipt, PendingOrdersSidebar, DonutChart), give 5 marketplace pages full editorial treatment, and align feature component styling (Cart, CheckoutPanel, ProductPicker) with the design tokens.

_Absorbs `ui-component-upgrades-133`'s component token-fix requirements (UI component upgrades), consolidated 2026-09-16._

## Design

Migrated verbatim from `openspec/specs/ui/page-redesign.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`ui-page-redesign` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Login Page Redesign

The Login page SHALL be redesigned with a premium, branded experience featuring the Cart Arc logo prominently, a split-layout (hero/brand left, form right on desktop), stacked on mobile. The form MUST use the enhanced Input primitive with floating labels and the primary button with spring animation. Background MUST use the grain texture.

#### Scenario: Login page has brand presence
- **GIVEN** a user navigates to /login
- **WHEN** the page renders
- **THEN** the Cart Arc logo, app name, and a branded hero section are visible

#### Scenario: Login form uses design tokens
- **GIVEN** the login form renders
- **WHEN** styles are applied
- **THEN** all colors come from CSS tokens — no hardcoded hex values

### Requirement: NotFound Page Redesign

The NotFound (404) page SHALL be redesigned with a visually engaging illustration or typographic treatment, the Cart Arc logo, a brief message, and a prominent "Return Home" button. It MUST feel premium, not like a default error page.

#### Scenario: 404 page is branded
- **GIVEN** a user navigates to a non-existent route
- **WHEN** the NotFound page renders
- **THEN** a branded 404 page with logo, message, and return button is displayed

### Requirement: Inventory Page Improvements

The Inventory page SHALL have its density improved with better spacing, card-based product display, and all hardcoded colors replaced with design tokens. Table/list views MUST use alternating tonal shifts per the "No-Line" rule.

#### Scenario: Inventory uses design tokens
- **GIVEN** the Inventory page renders
- **WHEN** styles are applied
- **THEN** all colors come from CSS tokens — no hardcoded hex values

### Requirement: SalesHistory Page Improvements

The SalesHistory page SHALL have density improvements and all hardcoded colors replaced with design tokens. Date filters and sale cards MUST use the enhanced Card primitive.

#### Scenario: SalesHistory uses design tokens
- **GIVEN** the SalesHistory page renders
- **WHEN** styles are applied
- **THEN** all colors come from CSS tokens — no hardcoded hex values

### Requirement: Orders Page Improvements

The Orders page SHALL have density improvements and all hardcoded colors replaced with design tokens. Order status badges MUST use the Badge primitive.

#### Scenario: Orders uses design tokens
- **GIVEN** the Orders page renders
- **WHEN** styles are applied
- **THEN** all colors come from CSS tokens — no hardcoded hex values

### Requirement: Marketplace Homepage Editorial Redesign

The Marketplace Homepage SHALL receive full editorial treatment with an asymmetric hero section, featured store cards with hover animations, category browsing section, and a curated "trending" section. The layout MUST break the grid-template feel with intentional asymmetry.

#### Scenario: Homepage has editorial hero
- **GIVEN** a user navigates to the marketplace homepage
- **WHEN** the page renders
- **THEN** an asymmetric hero section with large typography and imagery is displayed

#### Scenario: Homepage has featured stores
- **GIVEN** the homepage loads with store data
- **WHEN** the featured section renders
- **THEN** store cards with hover animations and editorial layout are visible

### Requirement: StartSelling Page Redesign

The StartSelling page SHALL be completely redesigned as a premium landing page with benefit sections, step-by-step process visualization, testimonials/social proof, and a prominent CTA. It MUST feel like a high-end SaaS landing page.

#### Scenario: StartSelling is a premium landing page
- **GIVEN** a user navigates to /start-selling
- **WHEN** the page renders
- **THEN** a multi-section landing page with hero, benefits, process, and CTA is displayed

### Requirement: CreateStore Page Redesign

The CreateStore page SHALL be redesigned with a premium form experience — stepped wizard or single-page with clear sections, enhanced Input primitives, and progress indication. All hardcoded colors MUST be replaced.

#### Scenario: CreateStore has premium form experience
- **GIVEN** a user navigates to /create-store
- **WHEN** the page renders
- **THEN** a branded, well-spaced form with clear sections and progress indication is displayed

### Requirement: StoreDetail Editorial Redesign

The StoreDetail page SHALL receive editorial treatment with a hero banner (store name, description, rating), product grid with hover effects, store info sidebar, and related stores section.

#### Scenario: StoreDetail has editorial layout
- **GIVEN** a user navigates to a store detail page
- **WHEN** the page renders
- **THEN** a hero banner, product grid, and info sidebar are displayed in editorial layout

### Requirement: StoreSearch Editorial Redesign

The StoreSearch page SHALL be redesigned with an editorial search experience — prominent search bar with glassmorphism, filter sidebar, and store result cards with hover animations.

#### Scenario: StoreSearch has editorial search experience
- **GIVEN** a user navigates to /search
- **WHEN** the page renders
- **THEN** a prominent glassmorphism search bar and editorial result cards are displayed

### Requirement: Checkout, Dashboard, Categories Pages Token Alignment

The Checkout, Dashboard, and Categories pages SHALL be verified and updated to ensure all colors use design tokens. Any remaining hardcoded values MUST be replaced. Density and spacing MUST follow the design system.

#### Scenario: All remaining pages use design tokens
- **GIVEN** Checkout, Dashboard, or Categories page renders
- **WHEN** styles are applied
- **THEN** all colors come from CSS tokens — no hardcoded hex values

### Requirement: Storefront Page Token Alignment

The Storefront page SHALL be verified and updated to ensure all colors use design tokens. The checkout flow MUST maintain premium quality.

#### Scenario: Storefront uses design tokens
- **GIVEN** the Storefront page renders
- **WHEN** styles are applied
- **THEN** all colors come from CSS tokens — no hardcoded hex values

### Requirement: PendingOrdersSidebar Hardcoded Color Fix

The PendingOrdersSidebar component SHALL have all hardcoded color values replaced with design tokens. The sidebar MUST use surface-container and primary tokens for its visual hierarchy.

#### Scenario: PendingOrdersSidebar uses tokens
- **GIVEN** the PendingOrdersSidebar renders
- **WHEN** styles are applied
- **THEN** all colors come from CSS tokens — no hardcoded hex values

### Requirement: DonutChart Hardcoded Color Fix

The DonutChart component (both .razor and .razor.cs) SHALL have all hardcoded color values replaced with design tokens or CSS-custom-property-driven values. Chart colors MUST be themeable and respond to the design token system.

#### Scenario: DonutChart uses themeable colors
- **GIVEN** the DonutChart renders
- **WHEN** colors are applied to chart segments
- **THEN** colors come from CSS tokens or configurable token-based palette

### Requirement: Receipt Component Token Alignment

The Receipt component SHALL have all hardcoded colors replaced with design tokens. The receipt layout MUST maintain print-friendliness while using the token system.

#### Scenario: Receipt uses design tokens
- **GIVEN** the Receipt component renders
- **WHEN** styles are applied
- **THEN** all colors come from CSS tokens — no hardcoded hex values

#### Scenario: Receipt still prints correctly
- **GIVEN** a user triggers print on a receipt
- **WHEN** the print preview renders
- **THEN** the receipt prints with correct layout and readable text

### Requirement: Remaining Feature Component Color Fixes

Cart, CheckoutPanel, and ProductPicker components SHALL have any remaining hardcoded color values replaced with design tokens.

#### Scenario: Cart uses design tokens
- **GIVEN** the Cart component renders
- **WHEN** styles are applied
- **THEN** all colors come from CSS tokens

#### Scenario: CheckoutPanel uses design tokens
- **GIVEN** the CheckoutPanel component renders
- **WHEN** styles are applied
- **THEN** all colors come from CSS tokens

#### Scenario: ProductPicker uses design tokens
- **GIVEN** the ProductPicker component renders
- **WHEN** styles are applied
- **THEN** all colors come from CSS tokens

### Verification checklist

- [ ] Login Page Redesign — scenarios below stay green
- [ ] NotFound Page Redesign — scenarios below stay green
- [ ] Inventory Page Improvements — scenarios below stay green
- [ ] SalesHistory Page Improvements — scenarios below stay green
- [ ] Orders Page Improvements — scenarios below stay green
- [ ] Marketplace Homepage Editorial Redesign — scenarios below stay green
- [ ] StartSelling Page Redesign — scenarios below stay green
- [ ] CreateStore Page Redesign — scenarios below stay green
- [ ] StoreDetail Editorial Redesign — scenarios below stay green
- [ ] StoreSearch Editorial Redesign — scenarios below stay green
- [ ] Checkout, Dashboard, Categories Pages Token Alignment — scenarios below stay green
- [ ] Storefront Page Token Alignment — scenarios below stay green
- [ ] PendingOrdersSidebar Hardcoded Color Fix — scenarios below stay green
- [ ] DonutChart Hardcoded Color Fix — scenarios below stay green
- [ ] Receipt Component Token Alignment — scenarios below stay green
- [ ] Remaining Feature Component Color Fixes — scenarios below stay green

