---
spec_id: store-settings-112
title: Store Settings
status: implemented
created: 2026-09-16
---

# Spec: Store Settings (store-settings-112)

## Purpose

Stores differ in how they operate: whether shift closure requires an independent approver, which MercadoPago account settles their payments, which timezone their business day uses. This capability gives every store exactly one `StoreSettings` record holding those behaviors, ensured on first read, managed through store-scoped endpoints (writes Manager-only, with optimistic concurrency) and a Manager settings panel. The MercadoPago credential semantics on this record are owned by `store-mercadopago-credentials-110`; this spec owns the record's lifecycle, authorization, and concurrency.

_Migrated from `openspec/specs/store-settings/spec.md` (2026-09-16)._

## Synopsis

The system SHALL maintain exactly one `StoreSettings` record per store — created with defaults at store creation (seeded, registered, or admin-created) and ensured on first read if missing — with `RequireIndependentApprover` defaulting to `true`, MercadoPago credential fields empty, and timezone unset. Reads SHALL be store-scoped (`GET /api/stores/{id}/settings`); updates SHALL be Manager-only (`PUT /api/stores/{id}/settings`), validated, and guarded by `RowVersion` optimistic concurrency — a stale `RowVersion` SHALL be rejected with `409 Conflict`. The timezone SHALL be an optional IANA identifier; an unrecognized value SHALL be rejected with a validation error. Subsequent reads SHALL always reflect the last saved values.

## Acceptance criteria

### Requirement: Store settings exist for every store

The system SHALL maintain exactly one `StoreSettings` record per store. The record SHALL hold the store's configurable behaviors, including `RequireIndependentApprover` and the store's MercadoPago credential settings. The initial setting is `RequireIndependentApprover`, which SHALL default to `true` (strict separation of duties). MercadoPago credential settings SHALL be optional and empty by default.

#### Scenario: Settings record for a seeded store

- **WHEN** the demo data seeder creates a store
- **THEN** a `StoreSettings` record SHALL exist for that store
- **AND** `RequireIndependentApprover` SHALL be `true`

#### Scenario: Settings record for a store created via registration

- **WHEN** a store is created through public self-service registration
- **THEN** a `StoreSettings` record SHALL exist for that store
- **AND** `RequireIndependentApprover` SHALL be `true`

#### Scenario: Settings record for a store created by an admin

- **WHEN** a store is created through the store management flow
- **THEN** a `StoreSettings` record SHALL exist for that store
- **AND** `RequireIndependentApprover` SHALL be `true`

#### Scenario: Exactly one settings record per store

- **WHEN** settings are created or read for a store
- **THEN** the system SHALL never produce more than one `StoreSettings` record for that store
- **AND** a concurrent ensure that loses a unique-violation race SHALL return the existing record instead of failing

#### Scenario: MercadoPago credential settings default to empty

- **WHEN** a store is created
- **THEN** its MercadoPago credential settings are empty
- **AND** the store behaves as MercadoPago disabled until credentials are configured (see `store-mercadopago-credentials-110`)

### Requirement: Settings are returned when read

The system SHALL expose a store-scoped read of a store's settings. When no settings record exists for the store yet, the system SHALL create one with the default values and return those defaults.

#### Scenario: Reading existing settings

- **WHEN** an authenticated user of a store reads the store's settings
- **THEN** the system SHALL return the stored settings values

#### Scenario: Reading settings with no record yet

- **WHEN** an authenticated user of a store reads settings that do not exist yet
- **THEN** the system SHALL create a settings record with the default values
- **AND** the system SHALL return the default values

#### Scenario: Reading settings of a nonexistent store

- **WHEN** settings are read for a store id that does not exist
- **THEN** the response SHALL be `404 Not Found`

#### Scenario: Reading another store's settings is denied

- **WHEN** an authenticated user of store A reads the settings of store B
- **THEN** the system SHALL deny the request with `403 Forbidden` (per the `store-isolation-109` store scoping)
- **AND** no settings from store B SHALL be returned

### Requirement: Settings are updated by a Manager of the store

A Manager SHALL be able to update the settings of their own store. Non-managers SHALL NOT update settings, and no user SHALL update another store's settings. Updated values SHALL persist and be returned by subsequent reads.

#### Scenario: Manager updates their own store's settings

- **WHEN** a Manager of a store updates the store's settings with valid values
- **THEN** the update SHALL persist
- **AND** a subsequent read SHALL return the updated values

#### Scenario: Cashier attempts to update settings

- **WHEN** a non-Manager user attempts to update settings
- **THEN** the system SHALL deny the request

#### Scenario: Manager attempts to update another store's settings

- **WHEN** a Manager of store A attempts to update the settings of store B
- **THEN** the system SHALL deny the request with `403 Forbidden`
- **AND** store B's settings SHALL NOT be modified

### Requirement: Reconciliation honors the store's setting

The reconciliation approval and adjustment flow SHALL respect the store's `RequireIndependentApprover` setting when deciding whether the user who closed a shift may approve or adjust it. The default behavior (strict separation of duties) SHALL remain unchanged when the setting is enabled.

#### Scenario: Separation of duties enabled

- **WHEN** a store has `RequireIndependentApprover = true`
- **THEN** the reconciliation flow SHALL reject self-approval and self-adjustment as defined by the `cash-management` capability

#### Scenario: Separation of duties disabled

- **WHEN** a store has `RequireIndependentApprover = false`
- **THEN** the reconciliation flow SHALL allow a Manager to approve or adjust a shift they closed themselves, as defined by the `cash-management` capability

### Requirement: Manager settings panel

Managers SHALL have a settings panel in the management surface to view and edit their store's settings, including the store's MercadoPago credentials. The panel SHALL validate input before saving and SHALL show the result of the save. Credential fields SHALL be displayed masked and edited only by Managers.

#### Scenario: Panel loads current settings

- **WHEN** a Manager opens the settings panel
- **THEN** the panel SHALL display the current values of the store's settings
- **AND** MercadoPago credential fields SHALL be shown masked or as configured/not-configured indicators

#### Scenario: Panel saves valid changes

- **WHEN** a Manager changes a setting to a valid value and confirms
- **THEN** the change SHALL be sent to the API
- **AND** the panel SHALL show a success confirmation

#### Scenario: Panel rejects invalid changes

- **WHEN** a Manager attempts to save a setting with an invalid value
- **THEN** the panel SHALL show a validation error
- **AND** the invalid value SHALL NOT be sent to the API

#### Scenario: Panel shows save errors

- **WHEN** the API rejects a settings update (validation failure or concurrency conflict)
- **THEN** the panel SHALL show an error message to the Manager

### Requirement: MercadoPago credentials are managed through store settings

The system SHALL expose the store's MercadoPago credentials through the existing store-scoped settings endpoints (`GET`/`PUT /api/stores/{id}/settings`) and the Manager settings panel. Reads SHALL return masked credential values, updates SHALL be Manager-only, and updates SHALL honor the same `RowVersion` concurrency as other settings. Credential semantics are owned by `store-mercadopago-credentials-110`.

#### Scenario: Read includes masked credential state

- **WHEN** an authorized user reads a store's settings
- **THEN** the response includes the MercadoPago credential state (configured or not) with masked values
- **AND** no plaintext credential value is returned

#### Scenario: Manager updates credentials through settings

- **WHEN** a Manager updates the store's MercadoPago credentials via the settings endpoint
- **THEN** the update is saved with the current `RowVersion`
- **AND** a subsequent read returns the updated masked credential state

#### Scenario: Stale concurrency token is rejected

- **WHEN** a Manager submits a settings update with a stale `RowVersion`
- **THEN** the update is rejected with `409 Conflict`
- **AND** the stored values are not modified

### Requirement: Store timezone is configurable per store

Each store's settings SHALL include a timezone identifier (IANA format) representing the store's business timezone. The timezone SHALL be optional; when unset, consumers fall back to device/browser detection and then UTC as defined by the `sales-time-display` capability. A Manager SHALL be able to view and edit the timezone through the store settings endpoints and the Manager settings panel, subject to the same authorization and concurrency rules as other settings.

#### Scenario: New stores have no timezone configured

- **WHEN** a store's settings record is created (seeded, registered, or admin-created)
- **THEN** the timezone SHALL be unset by default

#### Scenario: Panel offers detected default

- **WHEN** a Manager opens the settings panel and the store has no timezone configured
- **THEN** the panel SHALL propose the timezone detected from the Manager's browser as the initial value

#### Scenario: Manager sets a valid timezone

- **WHEN** a Manager saves the store's settings with a valid IANA timezone identifier
- **THEN** the update SHALL persist and subsequent reads SHALL return it

#### Scenario: Invalid timezone rejected

- **WHEN** a Manager submits a value that is not a recognized IANA timezone identifier
- **THEN** the update SHALL be rejected with a validation error naming the invalid value and the stored value SHALL NOT change

#### Scenario: Empty timezone clears the override

- **WHEN** a Manager saves the settings with an empty timezone value
- **THEN** the stored override SHALL be cleared
- **AND** the store falls back to the device/UTC resolution chain

#### Scenario: Update honors concurrency rules

- **WHEN** a Manager submits a timezone change together with a stale `RowVersion`
- **THEN** the update SHALL be rejected like any other settings update

### Requirement: Updated settings are reflected after save

After a settings update is saved, subsequent reads of the settings SHALL return the updated values.

#### Scenario: Settings visible immediately after save

- **WHEN** a Manager saves a settings update
- **THEN** the next read of those settings SHALL return the updated values
- **AND** the panel SHALL not show the previous values from cache

### Verification checklist

- [ ] Store settings exist for every store — scenarios below stay green
- [ ] Settings are returned when read — scenarios below stay green
- [ ] Settings are updated by a Manager of the store — scenarios below stay green
- [ ] Reconciliation honors the store's setting — scenarios below stay green
- [ ] Manager settings panel — scenarios below stay green
- [ ] MercadoPago credentials are managed through store settings — scenarios below stay green
- [ ] Store timezone is configurable per store — scenarios below stay green
- [ ] Updated settings are reflected after save — scenarios below stay green
