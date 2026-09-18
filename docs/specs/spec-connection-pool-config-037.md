---
spec_id: connection-pool-config-037
title: Connection Pool Config
status: implemented
created: 2026-09-16
---

# Spec: Connection Pool Config (connection-pool-config-037)

## Purpose

Database connection behavior differs per environment (a developer laptop, a single ACA replica, a scaled-out production deployment), so every Npgsql pooling parameter and EF Core retry policy must be tunable through configuration with safe defaults — without code changes or rebuilds. This spec owns the `Database:ConnectionPool` contract; the connection string itself is owned by `configuration-036`.

## Synopsis

All Npgsql pool settings — `MaxPoolSize` (80), `MinPoolSize` (5), `ConnectionLifetimeSeconds` (600), `ConnectionPruningIntervalSeconds` (30), `CommandTimeoutSeconds` (60) — are read from `Database:ConnectionPool` and applied to the `NpgsqlConnectionStringBuilder` used to register `PosDbContext`. Transient-failure retry is enabled through `EnableRetryOnFailure` with `MaxRetryCount` (3) and `MaxRetryDelaySeconds` (10) from the same section. Every setting is overridable via `Database__ConnectionPool__*` environment variables by standard ASP.NET Core precedence.

## Acceptance criteria

### Requirement: Configurable connection pool
All Npgsql connection pool settings SHALL be configurable via the `Database:ConnectionPool` configuration section, with the defaults `MaxPoolSize=80`, `MinPoolSize=5`, `ConnectionLifetimeSeconds=600`, `ConnectionPruningIntervalSeconds=30`, and `CommandTimeoutSeconds=60`.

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

#### Scenario: Malformed values abort startup
- **WHEN** a `Database:ConnectionPool` value is not a valid integer
- **THEN** startup SHALL fail with a configuration-binding error rather than silently using a partial pool configuration

### Requirement: Retry on transient failures
The system SHALL retry database operations on transient failures via EF Core's `EnableRetryOnFailure` execution strategy.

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

- [ ] Configurable connection pool — set each `Database:ConnectionPool` key and assert the built `NpgsqlConnectionStringBuilder`/EF options; assert all five defaults when unset
- [ ] Retry on transient failures — assert `EnableRetryOnFailure` is configured with the configured/default count and delay
- [ ] Environment variable override — set `Database__ConnectionPool__MaxPoolSize` and assert it wins over appsettings.json

*Migrated from `openspec/specs/connection-pool-config/spec.md` during the OpenSpec → ArggonManager governance migration (2026-09-16); retired OpenSpec tree archived under `backup/2026-09-16/openspec/`.*
