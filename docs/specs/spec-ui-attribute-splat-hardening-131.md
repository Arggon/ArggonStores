---
spec_id: ui-attribute-splat-hardening-131
title: UI Attribute Splat Hardening
status: implemented
created: 2026-09-16
---

# Spec: UI Attribute Splat Hardening (ui-attribute-splat-hardening-131)

## Purpose

Security constraints for reusable UI components that capture unmatched attributes (`CaptureUnmatchedValues`) and splat them onto a rendered DOM element. Blazor does not sanitize splatted attribute names — in WebAssembly they reach the real DOM via `setAttribute`, where `on*` attributes with string values become live inline event handlers. This capability defines the denylist, violation reporting, and documentation contract that keep the splatted surface safe. Scope: the UI primitives in `Components/UI/` that splat `AdditionalAttributes`. Invariant: no `on*` attribute passed by a caller may reach the rendered DOM through a splat.

## Synopsis

The hardened splat components (`Button`, `PagerNav`) SHALL remove any splatted attribute whose name starts with `on` (case-insensitive) before rendering, so the rendered element never receives an `on*` attribute through the splat. WHEN an `on*` attribute is detected, the component SHALL throw `InvalidOperationException` naming the attribute in DEBUG builds, and SHALL log a warning naming the attribute (with line breaks scrubbed so a hostile name cannot forge log entries) and render without it in release builds. The hardened components' `AdditionalAttributes` parameter SHALL carry XML documentation listing acceptable attributes (`data-*`, `aria-*`, `id`, `title`, `style`) and warning that splat values are applied last and would override declared parameters. The `class` splat SHALL be merged into the component's computed classes rather than splatted, so caller classes are never dropped. Failure mode: WHEN an `on*` attribute reaches a hardened component's splat, the violation is always surfaced — a thrown exception (debug) or a logged warning (release) — never silently rendered.

_Known gap (reported 2026-09-16): `Input`, `LoadingSpinner`, and `QuantityStepper` also capture `CaptureUnmatchedValues` and splat them unfiltered — they do not block `on*` attributes, log violations, or carry the splat XML documentation. The requirements below apply to `Button` and `PagerNav` today; extending them to the remaining three primitives is filed as a follow-up._

## Acceptance criteria

### Requirement: UI components block event-handler attributes in splatted attributes
The hardened splat components (`Button`, `PagerNav`), which capture unmatched values (`CaptureUnmatchedValues`) and splat them onto a rendered DOM element, SHALL remove any attribute whose name starts with `on` (case-insensitive) from the splatted output before rendering. The rendered element MUST NOT receive any `on*` attribute through the splat.

#### Scenario: Caller passes an inline event handler through the splat
- **WHEN** a caller renders `<Button onclick="evil()" data-testid="storefront-add-1">` with `CaptureUnmatchedValues` enabled
- **THEN** the rendered `<button>` contains the `data-testid` attribute and does not contain any `onclick` attribute

#### Scenario: Attribute name casing is ignored
- **WHEN** a caller passes an attribute named `ONCLICK`, `OnMouseOver`, or any other `on`-prefixed casing variant
- **THEN** the attribute is treated as an `on*` attribute and is not rendered on the element

### Requirement: Splatted attribute violations are surfaced to developers
When an `on*` attribute is detected in the splat, the component SHALL surface the violation: in DEBUG builds it SHALL throw an exception naming the offending attribute; in release builds it SHALL log a warning identifying the offending attribute and continue rendering without it.

#### Scenario: Debug build throws at render time
- **WHEN** the application runs with DEBUG defined and a caller passes an `on*` attribute through the splat
- **THEN** rendering throws an `InvalidOperationException` whose message identifies the offending attribute name and points to the component's event parameter instead

#### Scenario: Release build degrades gracefully
- **WHEN** the application runs in release configuration and a caller passes an `on*` attribute through the splat
- **THEN** the attribute is omitted from the rendered element, a warning is logged naming the attribute (line breaks in the name scrubbed), and rendering completes normally

#### Scenario: A class splat is merged, not dropped
- **WHEN** a caller passes `class="mt-2"` through the splat to a hardened component
- **THEN** the rendered element's class list includes the caller's classes merged with the component's computed classes
- **AND** the `class` attribute itself is never splatted raw onto the element

### Requirement: Acceptable splatted attributes are documented on the component
The hardened components' splat parameter SHALL carry XML documentation listing which attributes are acceptable through the splat (`data-*`, `aria-*`, `id`, `title`, `style`), stating that `on*` attributes are blocked, and warning that attributes colliding with the component's declared parameters (`type`, `disabled`, `class`) must not be splatted because the splat is applied last and would override them, so the contract is visible to callers via IntelliSense.

#### Scenario: Developer inspects the parameter documentation
- **WHEN** a developer inspects the splat parameter (`AdditionalAttributes`) of the component in the IDE
- **THEN** the XML documentation describing acceptable attributes and the `on*` blocklist is shown

### Verification checklist

- [ ] UI components block event-handler attributes in splatted attributes — scenarios below stay green
- [ ] Splatted attribute violations are surfaced to developers — scenarios below stay green
- [ ] Acceptable splatted attributes are documented on the component — scenarios below stay green

