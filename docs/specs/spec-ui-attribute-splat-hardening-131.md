---
spec_id: ui-attribute-splat-hardening-131
title: UI Attribute Splat Hardening
status: implemented
created: 2026-09-16
---

# Spec: UI Attribute Splat Hardening (ui-attribute-splat-hardening-131)

## Purpose

# ui/attribute-splat-hardening Specification

Security constraints for reusable UI components that capture unmatched attributes (`CaptureUnmatchedValues`) and splat them onto a rendered DOM element. Blazor does not sanitize splatted attribute names — in WebAssembly they reach the real DOM via `setAttribute`, where `on*` attributes with string values become live inline event handlers. This capability defines the denylist, violation reporting, and documentation contract that keep the splatted surface safe.

## Design

Migrated verbatim from `openspec/specs/ui/attribute-splat-hardening/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`ui-attribute-splat-hardening` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: UI components block event-handler attributes in splatted attributes
Reusable UI components that capture unmatched values (`CaptureUnmatchedValues`) and splat them onto a rendered DOM element SHALL remove any attribute whose name starts with `on` (case-insensitive) from the splatted output before rendering. The rendered element MUST NOT receive any `on*` attribute through the splat.

#### Scenario: Caller passes an inline event handler through the splat
- **WHEN** a caller renders `<Button onclick="evil()" data-testid="storefront-add-1">` with `CaptureUnmatchedValues` enabled
- **THEN** the rendered `<button>` contains the `data-testid` attribute and does not contain any `onclick` attribute

#### Scenario: Attribute name casing is ignored
- **WHEN** a caller passes an attribute named `ONCLICK`, `OnMouseOver`, or any other `on`-prefixed casing variant
- **THEN** the attribute is treated as an `on*` attribute and is not rendered on the element

### Requirement: Splatted attribute violations are surfaced to developers
When an `on*` attribute is detected in the splat, the component SHALL surface the violation: in DEBUG builds it SHALL throw an exception naming the offending attribute; in release builds it SHALL log a warning identifying the offending attribute and continue rendering without it.

#### Scenario: Debug build fails fast
- **WHEN** the application runs with DEBUG defined and a caller passes an `on*` attribute through the splat
- **THEN** rendering throws an exception whose message identifies the offending attribute name

#### Scenario: Release build degrades gracefully
- **WHEN** the application runs in release configuration and a caller passes an `on*` attribute through the splat
- **THEN** the attribute is omitted from the rendered element, a warning is logged naming the attribute, and rendering completes normally

### Requirement: Acceptable splatted attributes are documented on the component
The component's splat parameter SHALL carry XML documentation listing which attributes are acceptable through the splat (`data-*`, `aria-*`, `id`, `title`, `style`), stating that `on*` attributes are blocked, and warning that attributes colliding with the component's declared parameters (`type`, `disabled`, `class`) must not be splatted because the splat is applied last and would override them, so the contract is visible to callers via IntelliSense.

#### Scenario: Developer inspects the parameter documentation
- **WHEN** a developer inspects the splat parameter (`AdditionalAttributes`) of the component in the IDE
- **THEN** the XML documentation describing acceptable attributes and the `on*` blocklist is shown

### Verification checklist

- [ ] UI components block event-handler attributes in splatted attributes — scenarios below stay green
- [ ] Splatted attribute violations are surfaced to developers — scenarios below stay green
- [ ] Acceptable splatted attributes are documented on the component — scenarios below stay green

