---
spec_id: ui-component-upgrades-133
title: UI Component Upgrades
status: implemented
created: 2026-09-16
---

# Spec: UI Component Upgrades (ui-component-upgrades-133)

## Purpose

# Component Upgrades

Fix 6 components with hardcoded colors (PendingOrdersSidebar, DonutChart, Receipt, Cart, CheckoutPanel, ProductPicker), enhance all 9 UI primitives with richer hover/active states, and add spring-physics motion to interactive elements.

## Design

Migrated verbatim from `openspec/specs/ui/component-upgrades.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`ui-component-upgrades` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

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

### Requirement: Button Primitive Enhancement

The Button UI primitive SHALL have enhanced hover and active states with spring-physics easing. Primary buttons MUST have a subtle gradient shift on hover. All buttons MUST have a tactile press-down effect on :active using spring easing.

#### Scenario: Button hover has spring transition
- **GIVEN** a user hovers over a primary button
- **WHEN** the :hover state triggers
- **THEN** the button transitions with spring easing and subtle visual change

#### Scenario: Button active has press effect
- **GIVEN** a user clicks a button
- **WHEN** the :active state triggers
- **THEN** the button scales down slightly with spring easing

### Requirement: Input Primitive Enhancement

The Input UI primitive SHALL have enhanced focus states with a primary-colored ring animation, floating label support, and spring-physics transitions.

#### Scenario: Input focus has animated ring
- **GIVEN** a user focuses an input field
- **WHEN** the :focus state triggers
- **THEN** a primary-colored ring animates in with spring easing

### Requirement: Card Primitive Enhancement

The Card UI primitive SHALL have enhanced hover states with shadow elevation change and subtle scale transform using spring easing. Cards MUST lift on hover.

#### Scenario: Card hover lifts with shadow
- **GIVEN** a user hovers over a card
- **WHEN** the :hover state triggers
- **THEN** the card elevates with increased shadow and subtle scale

### Requirement: Badge, EmptyState, LoadingSpinner, NumericKeypad, Skeleton, Toast Enhancements

The remaining 6 UI primitives SHALL have their hover/active/transition states enhanced to match the premium brand feel. Each MUST use design tokens and spring-physics easing where applicable.

#### Scenario: Badge has refined appearance
- **GIVEN** a Badge renders
- **WHEN** styles are applied
- **THEN** the badge uses design tokens with refined padding and typography

#### Scenario: Toast uses spring animation
- **GIVEN** a toast notification appears
- **WHEN** the enter animation plays
- **THEN** the toast slides in with spring easing

#### Scenario: LoadingSpinner matches brand
- **GIVEN** a loading spinner renders
- **WHEN** it animates
- **THEN** the spinner uses the primary color and smooth easing

### Requirement: Global Zero-Hardcoded-Color Policy

After all component upgrades, NO .razor file in the entire Blazor project SHALL contain hardcoded hex color values. All colors MUST reference CSS custom properties or Tailwind token classes.

#### Scenario: Zero hardcoded colors in entire project
- **GIVEN** the complete Blazor project
- **WHEN** all .razor files are scanned
- **THEN** zero instances of hardcoded hex color values are found

### Verification checklist

- [ ] PendingOrdersSidebar Hardcoded Color Fix — scenarios below stay green
- [ ] DonutChart Hardcoded Color Fix — scenarios below stay green
- [ ] Receipt Component Token Alignment — scenarios below stay green
- [ ] Remaining Feature Component Color Fixes — scenarios below stay green
- [ ] Button Primitive Enhancement — scenarios below stay green
- [ ] Input Primitive Enhancement — scenarios below stay green
- [ ] Card Primitive Enhancement — scenarios below stay green
- [ ] Badge, EmptyState, LoadingSpinner, NumericKeypad, Skeleton, Toast Enhancements — scenarios below stay green
- [ ] Global Zero-Hardcoded-Color Policy — scenarios below stay green

