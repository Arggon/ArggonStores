---
spec_id: ui-brand-identity-132
title: UI Brand Identity
status: implemented
created: 2026-09-16
---

# Spec: UI Brand Identity (ui-brand-identity-132)

## Purpose

# Brand Identity

Establish the visual brand identity for ArggonStores including the "Cart Arc" logo mark, favicon, evolved color palette, typography refinements, and documented brand guidelines.

## Design

Migrated verbatim from `openspec/specs/ui/brand-identity.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`ui-brand-identity` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Cart Arc Logo Mark

The system SHALL provide an SVG logo mark called "The Cart Arc" — a sweeping arc that forms a cart silhouette. The logo MUST be defined as an inline-capable SVG and stored at wwwroot/logo.svg.

#### Scenario: Logo renders in app header
- **GIVEN** a user navigates to any page in the application
- **WHEN** the layout header renders
- **THEN** the Cart Arc SVG logo is visible in the top-left corner at 32x32px

#### Scenario: Logo renders on login page
- **GIVEN** a user navigates to /login
- **WHEN** the login page renders
- **THEN** the Cart Arc logo appears centered above the form at 64x64px

#### Scenario: Logo renders in loading screen
- **GIVEN** the Blazor WASM runtime is initializing
- **WHEN** the loading screen is displayed
- **THEN** the Cart Arc logo appears centered with a subtle pulse animation

### Requirement: Favicon Replacement

The system SHALL replace the current favicon.png with a new 32x32px favicon featuring the Cart Arc mark. A 192x192px icon MUST also be provided for PWA use.

#### Scenario: Browser tab shows Cart Arc favicon
- **GIVEN** a user opens the application in a browser
- **WHEN** the page loads
- **THEN** the browser tab displays the Cart Arc favicon

### Requirement: Evolved Color Palette

The primary accent color SHALL be refined from #005bbf to a more saturated, premium blue. The palette MUST maintain WCAG AA contrast ratios against both dark and light surfaces. All color tokens MUST be defined as CSS custom properties in the @theme block of app.css.

#### Scenario: Primary color is refined blue
- **GIVEN** the CSS theme is loaded
- **WHEN** --color-primary is evaluated
- **THEN** the value is a refined blue (evolved from #005bbf) with premium saturation

#### Scenario: All surfaces maintain contrast
- **GIVEN** any text element using on-surface color
- **WHEN** rendered on any surface background
- **THEN** the contrast ratio is >= 4.5:1 (WCAG AA)

### Requirement: Typography Refinement

The system SHALL retain Manrope for headlines and Inter for body text. The typographic scale MUST be refined with improved tracking (letter-spacing) for display sizes and a clear modular scale for all text levels.

#### Scenario: Headlines use Manrope with refined tracking
- **GIVEN** a headline element (h1-h3) renders
- **WHEN** styles are applied
- **THEN** font-family is Manrope with tightened letter-spacing for display sizes

#### Scenario: Body text uses Inter with readable tracking
- **GIVEN** a body text element renders
- **WHEN** styles are applied
- **THEN** font-family is Inter with standard letter-spacing

### Requirement: Brand Guidelines Documentation

DESIGN.md SHALL be updated to document the Cart Arc logo usage rules, the evolved color palette with swatches, typography scale, and the premium dark visual mode direction.

#### Scenario: DESIGN.md contains logo section
- **GIVEN** a developer reads DESIGN.md
- **WHEN** they look for logo guidelines
- **THEN** a section describes the Cart Arc mark, its construction, and usage rules

### Verification checklist

- [ ] Cart Arc Logo Mark — scenarios below stay green
- [ ] Favicon Replacement — scenarios below stay green
- [ ] Evolved Color Palette — scenarios below stay green
- [ ] Typography Refinement — scenarios below stay green
- [ ] Brand Guidelines Documentation — scenarios below stay green

