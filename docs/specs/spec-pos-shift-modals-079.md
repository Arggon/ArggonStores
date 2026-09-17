---
spec_id: pos-shift-modals-079
title: POS Shift Modals
status: implemented
created: 2026-09-16
---

# Spec: POS Shift Modals (pos-shift-modals-079)

## Purpose

Give cashiers usable shift and cash-movement entry points at every viewport: the open-shift and pay-in/pay-out modals, the close-shift screen, and the sidebar shift summary must remain operable on a phone-sized POS terminal without sacrificing the desktop workflow. This spec owns the responsive layout of those shift entry points; the shift lifecycle and cash arithmetic they trigger are owned by `cash-management-026`, and the header badge that anchors the same actions is owned by `shift-header-badge-103`.

## Synopsis

The OpenShiftModal and CashMovementModal render as centered dialogs with responsive padding that remain fully usable below 768 px. The CloseShiftScreen keeps a centered layout and provides mobile-appropriate padding with interactive elements at a minimum touch target of 48x48 px. The CheckoutShiftStatus sidebar summary displays the open shift's time and expected balance on desktop (1024 px and wider) and is hidden below that breakpoint, where the header badge is the primary shift status indicator. No sidebar variant exposes action buttons; shift actions live in the header badge popover.

## Acceptance criteria

### Requirement: Shift modals usable on mobile viewports
The OpenShiftModal and CashMovementModal SHALL remain fully usable on viewports narrower than 768 px: the dialog keeps a single-column layout with reduced padding, a large amount/notes input, and a prominent full-width action button. On viewports 768 px or wider the same dialogs render with the standard centered layout.

#### Scenario: OpenShiftModal on mobile
- **WHEN** the cashier triggers the open shift modal on a viewport narrower than 768px
- **THEN** the modal SHALL render as a centered dialog with reduced padding, a large opening-balance input, and a prominent action button

#### Scenario: CashMovementModal on mobile
- **WHEN** the cashier triggers a pay-in or pay-out modal on a viewport narrower than 768px
- **THEN** the modal SHALL render as a centered dialog with a large amount input and a prominent action button

#### Scenario: Modals on desktop
- **WHEN** the cashier triggers a modal on a viewport 768px or wider
- **THEN** the modal SHALL render as a centered dialog with the standard padding

#### Scenario: Server rejection of a modal submission
- **WHEN** the server rejects a shift or cash-movement submission (for example no open shift, a non-positive amount, or a negative balance)
- **THEN** the modal SHALL remain open and display the server's error message in an error toast

*Note:* an earlier revision specified full-screen modal sheets below 768 px; the shipped implementation renders centered dialogs (`max-w-lg`, reduced `max-md` padding) at all viewports. The requirement above records the real behavior; closing that visual gap is tracked separately.

### Requirement: CloseShiftScreen mobile adjustments
The CloseShiftScreen SHALL provide appropriate padding and touch targets on mobile viewports.

#### Scenario: CloseShiftScreen on mobile
- **WHEN** the close shift screen is displayed on a viewport narrower than 768px
- **THEN** the screen SHALL have appropriate padding for mobile devices
- **THEN** all interactive elements SHALL meet minimum touch target size of 48x48px

#### Scenario: CloseShiftScreen on desktop
- **WHEN** the close shift screen is displayed on a viewport 768px or wider
- **THEN** the screen SHALL maintain the current centered layout

#### Scenario: CloseShiftScreen fails to load the shift
- **WHEN** the current shift cannot be loaded when the screen opens
- **THEN** the screen SHALL show an error state with a retry action instead of the balance details

### Requirement: Sidebar shift status desktop-only
The CheckoutShiftStatus component in the sidebar SHALL be simplified and restricted to desktop viewports (1024 px and wider).

#### Scenario: Sidebar status on desktop
- **WHEN** the POS is displayed on a viewport 1024px or wider
- **THEN** the sidebar SHALL display a simplified shift status showing time and expected balance
- **THEN** the sidebar status SHALL NOT include action buttons (those are in the header popover)

#### Scenario: Sidebar status on mobile
- **WHEN** the POS is displayed on a viewport narrower than 1024px
- **THEN** the sidebar shift status component SHALL NOT be displayed
- **THEN** the header badge SHALL be the primary shift status indicator

### Verification checklist

- [ ] Shift modals usable on mobile viewports — scenarios below stay green
- [ ] CloseShiftScreen mobile adjustments — scenarios below stay green
- [ ] Sidebar shift status desktop-only — scenarios below stay green

