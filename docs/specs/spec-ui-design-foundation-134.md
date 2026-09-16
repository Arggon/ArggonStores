---
spec_id: ui-design-foundation-134
title: UI Design Foundation
status: implemented
created: 2026-09-16
---

# Spec: UI Design Foundation (ui-design-foundation-134)

## Purpose

# Design Foundation

Overhaul the CSS foundation including design tokens, tinted shadows, grain/noise texture overlays, spring-physics animations, loading screen, PWA manifest, and HTML meta tags.

_Absorbs `ui-component-upgrades-133`'s motion and interactive-primitive requirements (UI component upgrades), consolidated 2026-09-16. Where both specs described the button press effect, this spec's spring-feedback scenario (with overshoot) is authoritative._

Scope: the token definitions in the `@theme` block of `Styles/app.css`, the global texture/animation infrastructure, the WASM loading screen, the PWA manifest, and `index.html` metadata. The token *values* (palette colors, fonts) are owned by `ui-brand-identity-132`; per-page token adoption by `ui-page-redesign-137`; layout chrome by `ui-layout-system-135`. Invariant: `Styles/app.css` is the single token source; components reference tokens, never restate values.

## Synopsis

The `@theme` block of `Styles/app.css` SHALL define the complete token surface: the `--color-*` palette, tinted `--shadow-*` scale (sm, md, lg, xl, card, card-hover, hero, modal, glow) derived from `--color-primary` via `color-mix`, brand-gradient `--background-image-*` tokens, `--grain-opacity`, and the three spring easing curves (`--spring-bezier-enter/exit/press`). Shadows and brand gradients SHALL come only from these tokens — no hand-written `rgba(26,111,255,…)` literals in components. A global grain overlay SHALL render at `--grain-opacity` and SHALL render static (no animation) under `prefers-reduced-motion: reduce`. Animations for page entry, card hover, button press, and modal/sidebar transitions SHALL use the spring bezier tokens. The WASM loading screen SHALL be pure HTML/CSS in `index.html` and SHALL remain visible (static, non-broken) for as long as the runtime takes to boot, disappearing when the app mounts. WHEN Blazor fails to initialize, the loading screen SHALL stay up rather than leaving a blank page — the failure mode is a stuck branded screen, not an unstyled document.

## Acceptance criteria

### Requirement: CSS Token System Overhaul

The app.css @theme block SHALL be updated with the evolved color palette. Duplicate CSS class definitions (glass-search, glass-modal appear twice) MUST be consolidated. New tokens for grain opacity, shadow tint colors, and animation spring parameters MUST be added. All brand-tinted shadows and gradients SHALL be defined as Tailwind v4 `@theme` tokens (generated `--shadow-*` / background tokens), not hand-written utility classes or inline arbitrary values.

#### Scenario: No duplicate CSS definitions
- **GIVEN** app.css is loaded
- **WHEN** the stylesheet is parsed
- **THEN** no CSS class is defined more than once

#### Scenario: All color tokens use CSS custom properties
- **GIVEN** any Blazor component uses a color
- **WHEN** it references a design token
- **THEN** the value comes from a --color-* custom property, not a hardcoded hex

#### Scenario: No inline brand color literals in components
- **GIVEN** any `.razor` source file in the Blazor project
- **WHEN** its classes and styles are inspected
- **THEN** no inline `rgba(26,111,255,α)` (or equivalent brand-blue literal) shadow or gradient value is present; shadows and brand gradients reference token-generated utility classes

#### Scenario: Shadow tint derives from the brand token
- **GIVEN** the shadow tokens are defined in the @theme block
- **WHEN** the primary brand color token changes
- **THEN** the shadow tint values derive from the primary color token and update with it

### Requirement: Tinted Shadow System

All shadows SHALL use tinted colors (derived from the primary/surface hue) instead of pure black/gray. The shadow scale MUST include at minimum: shadow-sm, shadow-md, shadow-lg, shadow-xl, shadow-card, shadow-card-hover, shadow-hero, shadow-modal. Shadows MUST be tinted toward the primary blue and exposed as Tailwind v4 `@theme` `--shadow-*` tokens so generated utilities support state variants.

#### Scenario: Card shadows use tinted color
- **GIVEN** a card component renders with the shadow-card utility
- **WHEN** the shadow is displayed
- **THEN** the shadow color is tinted toward the primary blue, not pure gray

#### Scenario: Shadow scale has all levels
- **GIVEN** app.css is loaded
- **WHEN** shadow utilities are available
- **THEN** shadow-sm, shadow-md, shadow-lg, shadow-xl, shadow-card, shadow-card-hover, shadow-hero, and shadow-modal are all defined as @theme tokens

#### Scenario: Shadow utilities support variants
- **GIVEN** a component uses a shadow token utility
- **WHEN** a state variant such as hover is applied
- **THEN** Tailwind generates the variant because the shadow comes from the @theme namespace

#### Scenario: No pure gray shadows
- **GIVEN** any `.razor` source file in the Blazor project
- **WHEN** its shadow classes are inspected
- **THEN** no shadow uses a pure black/gray tint (e.g., rgba(25,28,30,…) or rgba(15,23,42,…)); all shadows use the brand-tinted scale

### Requirement: Grain/Noise Texture Overlay

A subtle grain/noise texture SHALL be applied as a global overlay using a CSS pseudo-element or SVG filter. The texture MUST be subtle enough to not interfere with text readability but visible enough to add tactile depth. The overlay MUST respect prefers-reduced-motion (static, not animated grain).

#### Scenario: Grain texture visible on all pages
- **GIVEN** any page in the application renders
- **WHEN** the user looks at background surfaces
- **THEN** a subtle grain texture is visible adding tactile depth

#### Scenario: Grain does not affect text readability
- **GIVEN** text is rendered over a grain-textured surface
- **WHEN** the user reads the text
- **THEN** all text remains fully legible at normal viewing distance

#### Scenario: Grain is static under reduced motion
- **GIVEN** the user's OS enables prefers-reduced-motion
- **WHEN** any page renders
- **THEN** the grain overlay renders with no animation (`body::before { animation: none }` under the reduced-motion media query)
- **AND** the overlay remains `pointer-events: none`, so it cannot intercept clicks or other interaction

### Requirement: Spring Physics Animations

Page transitions, modals, and interactive elements SHALL use spring-physics easing curves (cubic-bezier approximations of spring dynamics) instead of linear or simple ease curves. Existing animations MUST be updated to use spring parameters. New spring-based keyframes MUST be added for: page-enter, card-hover, button-press, sidebar-toggle.

#### Scenario: Modal uses spring easing
- **GIVEN** a modal opens
- **WHEN** the modal animation plays
- **THEN** the animation uses a spring-like cubic-bezier with slight overshoot

#### Scenario: Button press has spring feedback
- **GIVEN** a user presses a primary button
- **WHEN** the :active state triggers
- **THEN** the button scales down with spring easing and returns with overshoot

### Requirement: Loading Screen

The index.html SHALL include a branded loading screen that displays during Blazor WASM initialization. The loading screen MUST show the Cart Arc logo, a subtle progress indicator, and the app name. It MUST be pure HTML/CSS (no JavaScript dependency) and disappear when the Blazor app mounts.

#### Scenario: Loading screen shows during init
- **GIVEN** a user performs a hard refresh
- **WHEN** the Blazor WASM runtime is loading
- **THEN** a branded loading screen with Cart Arc logo is visible

#### Scenario: Loading screen disappears on app mount
- **GIVEN** the Blazor WASM runtime has initialized
- **WHEN** the app component mounts
- **THEN** the loading screen is replaced by the application UI

### Requirement: PWA Manifest

A web app manifest (wwwroot/manifest.json) SHALL be created defining the app name, short name, theme_color (matching primary), background_color, display mode, and icon references. The manifest MUST be linked in index.html.

#### Scenario: Manifest is valid and linked
- **GIVEN** the application loads
- **WHEN** the browser requests the manifest
- **THEN** a valid manifest.json is served with name, icons, theme_color

### Requirement: HTML Meta Tags

index.html SHALL include complete meta tags: viewport, theme-color, description, og:title, og:description, og:image, twitter:card. Font preconnect hints for Google Fonts MUST be included.

#### Scenario: Meta tags are complete
- **GIVEN** the index.html is loaded
- **WHEN** the <head> is parsed
- **THEN** viewport, theme-color, description, and OpenGraph tags are present

### Requirement: Button Primitive Enhancement

The Button UI primitive SHALL have enhanced hover and active states with spring-physics easing. Primary buttons MUST have a subtle gradient shift on hover. All buttons MUST have a tactile press-down effect on :active using spring easing.

#### Scenario: Button hover has spring transition
- **GIVEN** a user hovers over a primary button
- **WHEN** the :hover state triggers
- **THEN** the button transitions with spring easing and subtle visual change

#### Scenario: Button active has press effect
- **GIVEN** a user clicks a button
- **WHEN** the :active state triggers
- **THEN** the button scales down slightly with spring easing and returns with overshoot (per the Spring Physics Animations requirement's spring feedback)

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

_Known gap (reported 2026-09-16): `Pages/Dashboard.razor` still violates this policy — inline `style="background-color: #fef3c7"` / `color: #92400e` and two inline `shadow-[0_4px_24px_rgba(26,111,255,0.07)]` literals. Tracked for a follow-up fix; the requirement stands as written._

#### Scenario: Zero hardcoded colors in entire project
- **GIVEN** the complete Blazor project
- **WHEN** all .razor files are scanned
- **THEN** zero instances of hardcoded hex color values are found

### Verification checklist

- [ ] CSS Token System Overhaul — scenarios below stay green
- [ ] Tinted Shadow System — scenarios below stay green
- [ ] Grain/Noise Texture Overlay — scenarios below stay green
- [ ] Spring Physics Animations — scenarios below stay green
- [ ] Loading Screen — scenarios below stay green
- [ ] PWA Manifest — scenarios below stay green
- [ ] HTML Meta Tags — scenarios below stay green
- [ ] Button Primitive Enhancement — scenarios below stay green
- [ ] Input Primitive Enhancement — scenarios below stay green
- [ ] Card Primitive Enhancement — scenarios below stay green
- [ ] Badge, EmptyState, LoadingSpinner, NumericKeypad, Skeleton, Toast Enhancements — scenarios below stay green
- [ ] Global Zero-Hardcoded-Color Policy — scenarios below stay green

