---
spec_id: db-migration-control-047
title: Db Migration Control
status: implemented
created: 2026-09-16
---

# Spec: Db Migration Control (db-migration-control-047)

## Purpose

In multi-instance deployments, unconditional startup migrations race (two replicas migrating simultaneously) and demo seed data must never leak into production. Migration and seeding are therefore independent, explicit configuration flags — off by default in committed appsettings, enabled per environment (dev: on; production ACA: injected at deploy time) — and always skipped in the Testing environment so integration tests own their schema.

## Synopsis

At startup, outside the Testing environment, the API reads `Database:AutoMigrate` and `Database:SeedData`; when either is set it opens a service scope, runs `MigrateAsync()` first and `DataSeeder.SeedAsync()` second, in that order. Committed `appsettings.json` defaults both flags to `false`; `appsettings.Development.json` sets both to `true`; the AppHost injects them at deploy time via parameters. In the Testing environment neither operation ever runs, regardless of configuration.

## Acceptance criteria

### Requirement: Configurable auto-migration
Database migration on startup SHALL be controlled by the `Database:AutoMigrate` configuration flag, not unconditional.

#### Scenario: Auto-migration disabled (committed default)
- **WHEN** `Database:AutoMigrate` is `false`
- **THEN** the startup process SHALL NOT call `db.Database.MigrateAsync()`

#### Scenario: Auto-migration enabled
- **WHEN** `Database:AutoMigrate` is `true`
- **THEN** the startup process SHALL call `db.Database.MigrateAsync()`

#### Scenario: Auto-migration skipped in Testing
- **WHEN** the environment is `Testing`
- **THEN** `db.Database.MigrateAsync()` SHALL NOT be called regardless of `AutoMigrate`

### Requirement: Explicit seed data flag
Data seeding SHALL be controlled by the separate `Database:SeedData` configuration flag, independent of migration.

#### Scenario: Seed data enabled
- **WHEN** `Database:SeedData` is `true`
- **THEN** the startup process SHALL call `DataSeeder.SeedAsync()`

#### Scenario: Seed data disabled (committed default)
- **WHEN** `Database:SeedData` is `false`
- **THEN** the startup process SHALL NOT call `DataSeeder.SeedAsync()`

#### Scenario: Seed skipped in Testing
- **WHEN** the environment is `Testing`
- **THEN** `DataSeeder.SeedAsync()` SHALL NOT be called regardless of `SeedData`

#### Scenario: Migration precedes seeding
- **WHEN** both `AutoMigrate` and `SeedData` are `true`
- **THEN** `MigrateAsync()` SHALL complete before `SeedAsync()` starts

### Requirement: Configuration defaults by environment
The committed configuration SHALL default both flags to `false`, with Development enabling them and deploy-time injection supplying them for production.

#### Scenario: Development defaults
- **WHEN** the environment is `Development` with no additional overrides
- **THEN** `Database:AutoMigrate` SHALL default to `true`
- **AND** `Database:SeedData` SHALL default to `true`

#### Scenario: Committed and production defaults
- **WHEN** the environment is `Production` (or the base `appsettings.json` is inspected)
- **THEN** `Database:AutoMigrate` SHALL default to `false`
- **AND** `Database:SeedData` SHALL default to `false`

### Verification checklist

- [ ] Configurable auto-migrate — toggle `Database:AutoMigrate` and assert `MigrateAsync()` runs or not; assert no migration under `Testing`
- [ ] Explicit seed data flag — toggle `Database:SeedData` and assert `SeedAsync()` runs or not; assert no seeding under `Testing` and migration-before-seed ordering
- [ ] Configuration defaults by environment — inspect base vs Development appsettings for `false`/`true` defaults

*Migrated from `openspec/specs/db-migration-control/spec.md` during the OpenSpec → ArggonManager governance migration (2026-09-16); retired OpenSpec tree archived under `backup/2026-09-16/openspec/`.*
