---
spec_id: shared-pager-navigation-102
title: Shared Pager Navigation
status: implemented
created: 2026-09-16
---

# Spec: Shared Pager Navigation (shared-pager-navigation-102)

## Purpose

Every list page with Previous/Next pagination — the storefront catalog, manager inventory, marketplace store search, cash shifts, cash reconciliation, sales history, and orders — renders the same shared pager component (`PagerNav`) instead of copy-pasted markup whose accessibility and busy behavior had already drifted apart once. This capability defines that component as the single source of the pager markup: a labeled navigation region with a page or row-range indicator, disabled states at page bounds and while the host loads, and host-controlled layout. Invariant: the host page owns pagination state and request gating; the pager only renders state and forwards page requests.

## Synopsis

The shared pager renders Previous/Next buttons and an indicator inside a `<nav>` labeled "paginación", and renders nothing when `TotalPages` is one or fewer. The indicator carries `aria-current="page"` and reads "Mostrando página X de Y" by default, or "Mostrando N - M de T" (the current page's row range) when the host supplies `TotalCount` and `PageSize`. Both buttons are real buttons whose decorative chevron icons are hidden from assistive technology, and the region is marked `aria-busy` with both controls disabled while the host reports a load in flight. Page requests go through one `PageChanged(int)` callback guarded to the `1..TotalPages` bounds, so an out-of-bounds click can never reach the host. Layout is host-controlled via a `Class` parameter, a `Justify` parameter (centered by default, `between` for table footers — no host `!important` overrides), and extra attributes (such as a stable `data-testid`) flow onto the region, while splatted `on*` handler attributes are rejected.

## Acceptance criteria

### Requirement: Paginated lists present shared Previous/Next pager controls
A list page with paginated data SHALL present Previous and Next controls together with an indicator, wrapped in a navigation region labeled for assistive technology, whenever the data spans more than one page. Selecting a control SHALL request the adjacent page from the hosting page, which remains the owner of the pagination state.

#### Scenario: Shopper views a multi-page list
- **WHEN** a list page renders data that spans more than one page
- **THEN** Previous and Next controls and the indicator SHALL be visible inside the labeled navigation region

#### Scenario: Single page hides controls
- **WHEN** the data spans one page or fewer
- **THEN** the pager controls SHALL NOT be rendered

#### Scenario: Selecting Next requests the next page
- **WHEN** the shopper selects Next while viewing page 1 of 3
- **THEN** the hosting page SHALL receive a request for page 2
- **AND** once the host updates its state, the indicator SHALL show page 2 of 3

### Requirement: The indicator shows a simple page counter or a row-range counter
By default the indicator SHALL read "Mostrando página X de Y". When the host supplies both `TotalCount` and `PageSize`, the indicator SHALL instead read "Mostrando N - M de T", where N and M bound the current page's rows within the total and M never exceeds T. Omitting either parameter SHALL keep the simple counter so existing hosts are unaffected.

#### Scenario: Range counter on a table footer
- **WHEN** a host rendering page 2 of 45 rows at 20 rows per page supplies `TotalCount` and `PageSize`
- **THEN** the indicator SHALL read "Mostrando 21 - 40 de 45"

#### Scenario: Range counter clamps on the final partial page
- **WHEN** a host rendering the last page of 45 rows at 20 rows per page supplies `TotalCount` and `PageSize`
- **THEN** the indicator SHALL read "Mostrando 41 - 45 de 45"

#### Scenario: Hosts without range data keep the simple counter
- **WHEN** the host does not supply `TotalCount` and `PageSize`
- **THEN** the indicator SHALL read "Mostrando página X de Y" as before

### Requirement: Pager controls are disabled at page bounds
The Previous control SHALL be unusable while the first page is displayed and the Next control SHALL be unusable while the last page is displayed, and unusable controls SHALL NOT trigger a page request.

#### Scenario: First page disables Previous
- **WHEN** the shopper is on page 1 of any multi-page list
- **THEN** the Previous control SHALL be disabled

#### Scenario: Last page disables Next
- **WHEN** the shopper is on the last page
- **THEN** the Next control SHALL be disabled

### Requirement: Pager reflects the host's loading state
While the hosting page is fetching data for a page transition, the pager SHALL mark itself busy and SHALL disable both controls; when the data is applied or an error is surfaced, the pager SHALL return to its normal state. The disabling is a visual and assistive-technology affordance only: the hosting page owns request gating, so it SHALL NOT issue a duplicate request for a page transition already in flight.

#### Scenario: Load in flight
- **WHEN** the host page reports that a page transition is in flight
- **THEN** the pager SHALL be marked busy for assistive technology
- **AND** both controls SHALL be disabled

#### Scenario: Load finishes
- **WHEN** the host page finishes applying the new page's data
- **THEN** the busy marking SHALL be cleared
- **AND** the controls SHALL be re-enabled according to the new page position

#### Scenario: Duplicate click while a load is in flight
- **WHEN** a click reaches the hosting page while its page transition is still in flight
- **THEN** the hosting page SHALL NOT issue a second request for that transition

### Requirement: Pager is announced as a labeled navigation region
The pager SHALL be exposed as a navigation region with an accessible label, the indicator SHALL mark the current position for assistive technology, and the Previous/Next controls SHALL be real buttons with accessible names that consist only of their labels — decorative chevron icons SHALL be hidden from assistive technology.

#### Scenario: Assistive technology identifies the pager
- **WHEN** a shopper using assistive technology reaches the pager
- **THEN** it SHALL be announced as a navigation region with its label
- **AND** the current position SHALL be identifiable from the indicator

#### Scenario: Chevron icons stay out of accessible names
- **WHEN** assistive technology announces the Previous or Next control
- **THEN** the accessible name SHALL be "Anterior" or "Siguiente" without the chevron ligature text

### Requirement: Pager adapts to its host page layout
The pager SHALL support the layout contexts of its host pages — centered below catalog or search results, or as a table footer with the indicator and controls spread apart — through its `Class` and `Justify` parameters, without each host duplicating the pager's markup or overriding its alignment with `!important`.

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
- [ ] The indicator shows a simple page counter or a row-range counter — scenarios below stay green
- [ ] Pager controls are disabled at page bounds — scenarios below stay green
- [ ] Pager reflects the host's loading state — scenarios below stay green
- [ ] Pager is announced as a labeled navigation region — scenarios below stay green
- [ ] Pager adapts to its host page layout — scenarios below stay green
- [ ] Pager exposes a stable identifier for automated tests — scenarios below stay green
- [ ] Misuse fails loudly instead of misbehaving silently — scenarios below stay green

