---
spec_id: shared-pager-navigation-102
title: Shared Pager Navigation
status: implemented
created: 2026-09-16
---

# Spec: Shared Pager Navigation (shared-pager-navigation-102)

## Purpose

Three list pages — the storefront catalog, manager inventory, and marketplace store search — paginated with copy-pasted Previous/Next markup whose accessibility and busy behavior had already drifted apart once. This capability defines one shared pager component (`PagerNav`) as the single source of that markup: a labeled navigation region with a page indicator, disabled states at page bounds and while the host loads, and host-controlled layout. Invariant: the host page owns pagination state and request gating; the pager only renders state and forwards page requests.

## Synopsis

The shared pager renders Previous/Next buttons and a "Mostrando página X de Y" indicator inside a `<nav>` labeled "paginación", and renders nothing when `TotalPages` is one or fewer. The indicator carries `aria-current="page"`, both buttons are real buttons, and the region is marked `aria-busy` with both controls disabled while the host reports a load in flight. Page requests go through one `PageChanged` callback guarded to the `1..TotalPages` bounds, so an out-of-bounds click can never reach the host. Layout is host-controlled via a `Class` parameter and extra attributes (such as a stable `data-testid`) flow onto the region, while splatted `on*` handler attributes are rejected.

## Acceptance criteria

### Requirement: Paginated lists present shared Previous/Next pager controls
A list page with paginated data SHALL present Previous and Next controls together with a "showing page X of Y" indicator, wrapped in a navigation region labeled for assistive technology, whenever the data spans more than one page. Selecting a control SHALL request the adjacent page from the hosting page, which remains the owner of the pagination state.

#### Scenario: Shopper views a multi-page list
- **WHEN** a list page renders data that spans more than one page
- **THEN** Previous and Next controls and the "showing page X of Y" indicator SHALL be visible inside the labeled navigation region

#### Scenario: Single page hides controls
- **WHEN** the data spans one page or fewer
- **THEN** the pager controls SHALL NOT be rendered

#### Scenario: Selecting Next requests the next page
- **WHEN** the shopper selects Next while viewing page 1 of 3
- **THEN** the hosting page SHALL receive a request for page 2
- **AND** once the host updates its state, the indicator SHALL show page 2 of 3

### Requirement: Pager controls are disabled at page bounds
The Previous control SHALL be unusable while the first page is displayed and the Next control SHALL be unusable while the last page is displayed, and unusable controls SHALL NOT trigger a page request.

#### Scenario: First page disables Previous
- **WHEN** the shopper is on page 1 of any multi-page list
- **THEN** the Previous control SHALL be disabled

#### Scenario: Last page disables Next
- **WHEN** the shopper is on the last page
- **THEN** the Next control SHALL be disabled

### Requirement: Pager reflects the host's loading state
While the hosting page is fetching data for a page transition, the pager SHALL mark itself busy and SHALL disable both controls; when the data is applied or an error is surfaced, the pager SHALL return to its normal state.

#### Scenario: Load in flight
- **WHEN** the host page reports that a page transition is in flight
- **THEN** the pager SHALL be marked busy for assistive technology
- **AND** both controls SHALL be disabled

#### Scenario: Load finishes
- **WHEN** the host page finishes applying the new page's data
- **THEN** the busy marking SHALL be cleared
- **AND** the controls SHALL be re-enabled according to the new page position

### Requirement: Pager is announced as a labeled navigation region
The pager SHALL be exposed as a navigation region with an accessible label, the page indicator SHALL mark the current page for assistive technology, and the Previous/Next controls SHALL be real buttons with accessible names.

#### Scenario: Assistive technology identifies the pager
- **WHEN** a shopper using assistive technology reaches the pager
- **THEN** it SHALL be announced as a navigation region with its label
- **AND** the current page SHALL be identifiable from the page indicator

### Requirement: Pager adapts to its host page layout
The pager SHALL support the layout contexts of its host pages — centered below catalog or search results, or as a table footer with the indicator and controls spread apart — without each host duplicating the pager's markup.

#### Scenario: Table footer layout
- **WHEN** a manager list page (for example, inventory) renders the pager under a table
- **THEN** the indicator and controls SHALL be laid out across the full width of the table footer

#### Scenario: Centered layout
- **WHEN** a customer-facing page (for example, storefront catalog or store search) renders the pager below results
- **THEN** the indicator and controls SHALL be centered beneath the results

### Requirement: Pager exposes a stable identifier for automated tests
A host page SHALL be able to give the pager region a stable identifier so automated tests can locate it, and the identifier SHALL NOT change the pager's behavior or appearance.

#### Scenario: Storefront test hook
- **WHEN** the storefront catalog renders the shared pager
- **THEN** the pager region SHALL carry the storefront's stable test identifier

### Requirement: Misuse fails loudly instead of misbehaving silently
When a host requests a page outside `1..TotalPages`, or when no `PageChanged` delegate is attached, the pager SHALL ignore the request without raising an event. When a host splats an inline event-handler attribute (an attribute whose name starts with `on`) onto the pager, the pager SHALL reject it — throwing in debug builds, logging a warning and dropping the attribute in release builds — so inline handlers can never reach the rendered region.

#### Scenario: Out-of-bounds page request is ignored
- **WHEN** the pager's internal handler receives a page request below 1 or above `TotalPages`
- **THEN** no `PageChanged` event is raised to the host

#### Scenario: Splatted inline handler is rejected
- **WHEN** a host passes an `on*` attribute (e.g. `onclick`) to the pager
- **THEN** debug builds throw an `InvalidOperationException` naming the attribute, and release builds log a warning and render the region without it

### Verification checklist

- [ ] Paginated lists present shared Previous/Next pager controls — scenarios below stay green
- [ ] Pager controls are disabled at page bounds — scenarios below stay green
- [ ] Pager reflects the host's loading state — scenarios below stay green
- [ ] Pager is announced as a labeled navigation region — scenarios below stay green
- [ ] Pager adapts to its host page layout — scenarios below stay green
- [ ] Pager exposes a stable identifier for automated tests — scenarios below stay green
- [ ] Misuse fails loudly instead of misbehaving silently — scenarios below stay green

