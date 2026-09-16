---
spec_id: connection-pool-config-037
title: Connection Pool Config
status: implemented
created: 2026-09-16
---

# Spec: Connection Pool Config (connection-pool-config-037)

## Purpose

Define configurable Npgsql connection pool settings to optimize database connection management across environments.

## Design

Migrated verbatim from `openspec/specs/connection-pool-config/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`connection-pool-config` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Configurable connection pool
All Npgsql connection pool settings SHALL be configurable via `Database:ConnectionPool` configuration section.

#### Scenario: MaxPoolSize configurable
- **WHEN** `Database:ConnectionPool:MaxPoolSize` is set
- **THEN** the Npgsql connection pool SHALL use that value as maximum pool size
- **WHEN** `Database:ConnectionPool:MaxPoolSize` is not set
- **THEN** the default SHALL be `80`

#### Scenario: MinPoolSize configurable
- **WHEN** `Database:ConnectionPool:MinPoolSize` is set
- **THEN** the Npgsql connection pool SHALL use that value as minimum pool size
- **WHEN** `Database:ConnectionPool:MinPoolSize` is not set
- **THEN** the default SHALL be `5`

#### Scenario: ConnectionLifetime configurable
- **WHEN** `Database:ConnectionPool:ConnectionLifetimeSeconds` is set
- **THEN** the Npgsql connection pool SHALL recycle connections after that many seconds
- **WHEN** `Database:ConnectionPool:ConnectionLifetimeSeconds` is not set
- **THEN** the default SHALL be `600`

#### Scenario: ConnectionPruningInterval configurable
- **WHEN** `Database:ConnectionPool:ConnectionPruningIntervalSeconds` is set
- **THEN** the Npgsql connection pruning interval SHALL be set to that value
- **WHEN** `Database:ConnectionPool:ConnectionPruningIntervalSeconds` is not set
- **THEN** the default SHALL be `30`

#### Scenario: CommandTimeout configurable
- **WHEN** `Database:ConnectionPool:CommandTimeoutSeconds` is set
- **THEN** the EF Core command timeout SHALL use that value
- **WHEN** `Database:ConnectionPool:CommandTimeoutSeconds` is not set
- **THEN** the default SHALL be `60`

### Requirement: Retry on transient failures
The system SHALL retry database operations on transient failures.

#### Scenario: Retry count configurable
- **WHEN** `Database:ConnectionPool:MaxRetryCount` is set
- **THEN** EF Core SHALL retry that many times on transient failures
- **WHEN** `Database:ConnectionPool:MaxRetryCount` is not set
- **THEN** the default SHALL be `3`

#### Scenario: Retry delay configurable
- **WHEN** `Database:ConnectionPool:MaxRetryDelaySeconds` is set
- **THEN** EF Core SHALL wait up to that many seconds between retries
- **WHEN** `Database:ConnectionPool:MaxRetryDelaySeconds` is not set
- **THEN** the default SHALL be `10`

### Requirement: Environment variable override
Every connection pool setting SHALL be overridable via environment variables.

#### Scenario: Env var overrides config
- **WHEN** `Database__ConnectionPool__MaxPoolSize` environment variable is set
- **THEN** the connection pool SHALL use the env var value over appsettings.json

### Verification checklist

- [ ] Configurable connection pool — scenarios below stay green
- [ ] Retry on transient failures — scenarios below stay green
- [ ] Environment variable override — scenarios below stay green

