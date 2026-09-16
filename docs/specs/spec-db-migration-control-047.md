---
spec_id: db-migration-control-047
title: Db Migration Control
status: implemented
created: 2026-09-16
---

# Spec: Db Migration Control (db-migration-control-047)

## Purpose

Define controlled database migration and seeding behavior to prevent race conditions in multi-instance deployments.

## Design

Migrated verbatim from `openspec/specs/db-migration-control/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`db-migration-control` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Configurable auto-migration
Database migration on startup SHALL be controlled by a configuration flag, not unconditional.

#### Scenario: Auto-migration disabled (default)
- **WHEN** `Database:AutoMigrate` is `false`
- **THEN** the startup process SHALL NOT call `db.Database.MigrateAsync()`

#### Scenario: Auto-migration enabled
- **WHEN** `Database:AutoMigrate` is `true`
- **THEN** the startup process SHALL call `db.Database.MigrateAsync()`

#### Scenario: Auto-migration skipped in Testing
- **WHEN** the environment is `Testing`
- **THEN** `db.Database.MigrateAsync()` SHALL NOT be called regardless of `AutoMigrate`

### Requirement: Explicit seed data flag
Data seeding SHALL be controlled by a separate configuration flag, independent of migration.

#### Scenario: Seed data enabled
- **WHEN** `Database:SeedData` is `true`
- **THEN** the startup process SHALL call `DataSeeder.SeedAsync()`

#### Scenario: Seed data disabled (default)
- **WHEN** `Database:SeedData` is `false`
- **THEN** the startup process SHALL NOT call `DataSeeder.SeedAsync()`

#### Scenario: Seed skipped in Testing
- **WHEN** the environment is `Testing`
- **THEN** `DataSeeder.SeedAsync()` SHALL NOT be called regardless of `SeedData`

### Requirement: Configuration defaults by environment
The configuration SHALL provide sensible defaults per environment.

#### Scenario: Development defaults
- **WHEN** the environment is `Development`
- **THEN** `Database:AutoMigrate` SHALL default to `true`
- **THEN** `Database:SeedData` SHALL default to `true`

#### Scenario: Production defaults
- **WHEN** the environment is `Production`
- **THEN** `Database:AutoMigrate` SHALL default to `false`
- **THEN** `Database:SeedData` SHALL default to `false`

### Verification checklist

- [ ] Configurable auto-migration — scenarios below stay green
- [ ] Explicit seed data flag — scenarios below stay green
- [ ] Configuration defaults by environment — scenarios below stay green

