---
spec_id: ui-brand-identity-132
title: UI Brand Identity
status: implemented
created: 2026-09-16
---

# Spec: UI Brand Identity (ui-brand-identity-132)

## Purpose

Establish the visual brand identity for ArggonStores including the "Cart Arc" logo mark, favicon, evolved color palette, typography refinements, and documented brand guidelines. Scope: brand assets in `wwwroot/`, the color and typography token values (owned here), and the brand sections of `DESIGN.md`. Per-page application of those tokens is owned by `ui-page-redesign-137`, layout chrome by `ui-layout-system-135`, and the token/shadow/animation mechanics by `ui-design-foundation-134`. Invariant: the token *values* defined here are the single brand source; `DESIGN.md` documents them and code consumes them.

## Synopsis

The app SHALL carry the "Cart Arc" brand mark — present as `wwwroot/logo.svg` (used by the PublicLayout header/footer) and rendered inline as SVG in the POS/Manager chrome, the Login page (64px, pulse animation), and the WASM loading screen. `wwwroot/favicon.svg` SHALL be the browser tab icon and `icon-192.png` the PWA icon; the legacy `favicon.png` SHALL no longer be referenced by `index.html`. The palette SHALL be centered on the saturated premium blue `#1a6fff` (`--color-primary`, evolved from `#005bbf`), with all color values defined as `@theme` custom properties in `Styles/app.css` per the zero-hardcoded-color policy owned by `ui-design-foundation-134`. Headlines SHALL use Manrope and body text Inter, with the scale documented in `DESIGN.md`. WHEN a brand asset file is missing or fails to load, the app SHALL still render (broken-image/default-icon indication) without a runtime error — assets are static files with no runtime coupling.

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

#### Scenario: Missing brand asset does not crash the app
- **WHEN** a brand asset file (`logo.svg`, `favicon.svg`) is missing or fails to download
- **THEN** the affected image/icon slot shows the browser's broken-image or default-icon indication
- **AND** the application renders and functions without a runtime error (brand assets are static files with no runtime coupling)

### Requirement: Favicon Replacement

The system SHALL use a Cart Arc favicon — `wwwroot/favicon.svg`, linked from `index.html` as the tab icon — replacing the previously referenced `favicon.png`. A 192x192px icon (`icon-192.png`) MUST also be provided for PWA/manifest use.

#### Scenario: Browser tab shows Cart Arc favicon
- **GIVEN** a user opens the application in a browser
- **WHEN** the page loads
- **THEN** the browser tab displays the Cart Arc favicon served from `favicon.svg`
- **AND** `index.html` does not reference the legacy `favicon.png`

### Requirement: Evolved Color Palette

The primary accent color SHALL be refined from #005bbf to a more saturated, premium blue. The palette MUST maintain WCAG AA contrast ratios against both dark and light surfaces. All color tokens MUST be defined as CSS custom properties in the @theme block of app.css.

#### Scenario: Primary color is refined blue
- **GIVEN** the CSS theme is loaded
- **WHEN** --color-primary is evaluated
- **THEN** the value is the refined brand blue `#1a6fff` (evolved from #005bbf), and it matches the `theme-color` meta tag in `index.html`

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

