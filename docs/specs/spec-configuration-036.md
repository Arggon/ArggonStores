---
spec_id: configuration-036
title: Configuration
status: implemented
created: 2026-09-16
---

# Spec: Configuration (configuration-036)

## Purpose

The solution runs identically in Aspire-orchestrated local development and in deployed Azure Container Apps, so every environment-specific value (database connection, API URL, secrets) must arrive through Aspire's configuration injection — never hardcoded — and missing critical values must abort startup with an actionable error message rather than misbehave at request time. This spec owns the configuration-injection contract; per-capability settings (connection pool tuning, CORS, migration flags) are owned by their own specs (`connection-pool-config-037`, `cors-config-039`, `db-migration-control-047`).

## Synopsis

The AppHost injects the PostgreSQL connection string as `ConnectionStrings__DefaultConnection` (Aspire's default name differs; this mapping is deliberate), and the API aborts startup with `InvalidOperationException` when it is absent. AppHost parameters (JWT secret, MercadoPago credentials, seed values) are injected as environment variables sourced from AppHost user-secrets, never committed to git, and `appsettings.json` ships non-sensitive defaults only. The Blazor WASM client resolves the API base URL from its `ApiBaseUrl` configuration value, falling back to Aspire's `services__api__http__0` endpoint then the host's own base address. Environment variables override file values per standard ASP.NET Core precedence, and production differs from development by using Entra ID authentication (credential-free connection strings) through `EnrichAzureNpgsqlDbContext`.

## Acceptance criteria

### Requirement: Connection string injection
The API SHALL receive its PostgreSQL connection string via Aspire's environment injection, and SHALL abort startup with `InvalidOperationException` when it is missing.

#### Scenario: Connection string auto-injected
- **GIVEN** the AppHost references the Postgres database resource
- **WHEN** the API starts
- **THEN** `ConnectionStrings__DefaultConnection` is set with the correct Postgres connection string
- **AND** it is NOT hardcoded in `appsettings.json`

#### Scenario: Missing connection string fails startup
- **WHEN** the API starts outside the Testing environment without `DefaultConnection`
- **THEN** startup SHALL fail with `InvalidOperationException` naming the missing connection string

#### Scenario: Credentials shape differs per mode
- **GIVEN** the API is started in development and deployed in production
- **WHEN** the injected connection string is inspected
- **THEN** in development it contains the container's generated credentials
- **AND** in production it contains no `Username`/`Password` values (Entra ID authentication via `EnrichAzureNpgsqlDbContext`)

### Requirement: API URL discovery
The frontend SHALL discover the API URL from injected configuration, never from hardcoded URLs.

#### Scenario: Blazor reads API URL from configuration
- **GIVEN** the AppHost exposes the API endpoint
- **WHEN** the Blazor WASM client starts
- **THEN** `HttpClient.BaseAddress` is set from the `ApiBaseUrl` configuration value
- **AND** the resolution falls back to Aspire's `services__api__http__0` endpoint value, then the app's host base address

#### Scenario: No hardcoded localhost:5000 in frontend
- **GIVEN** the Blazor source code
- **WHEN** I search for hardcoded API URLs like `localhost:5000`
- **THEN** none are found in service configuration

#### Scenario: Unreadable bootstrap config degrades gracefully
- **WHEN** the optional `appsettings.{Environment}.json` file is missing or not valid JSON at WASM startup
- **THEN** the client SHALL skip that file and continue with the remaining configuration sources

### Requirement: Secret preservation
Sensitive values (JWT secret, MercadoPago credentials, seed credentials) SHALL be supplied through AppHost parameters backed by user-secrets (development) or deploy-time secrets (production), and SHALL NOT be committed to git.

#### Scenario: Secrets injected at startup
- **GIVEN** the AppHost user-secrets contain `Jwt:Secret` and the MercadoPago parameter values
- **WHEN** the API starts via Aspire
- **THEN** these values are available via `builder.Configuration` inside the API process

#### Scenario: Committed files contain no secrets
- **GIVEN** `appsettings.json` and `appsettings.Development.json`
- **WHEN** I inspect them
- **THEN** no real secret values are present (empty strings or clearly-labeled dev-only placeholders)

### Requirement: Dev vs production configuration
Configuration SHALL support both development (Aspire) and production (ACA deploy) profiles, with environment variables overriding file values.

#### Scenario: appsettings.json has minimal defaults
- **GIVEN** the API project
- **WHEN** I inspect `appsettings.json`
- **THEN** it contains only non-sensitive defaults (no connection strings, no secrets)

#### Scenario: Environment variables take precedence
- **GIVEN** both `appsettings.json` and environment variables exist
- **WHEN** the API reads configuration
- **THEN** environment variable values override file values

### Verification checklist

- [ ] Connection string injection — start via AppHost; assert `ConnectionStrings__DefaultConnection` is injected; remove it and assert startup aborts with `InvalidOperationException`
- [ ] API URL discovery — start the WASM client; assert base-address resolution chain and graceful skip of a missing environment config file
- [ ] Secret preservation — assert values reach the API via AppHost parameters and that committed files carry none
- [ ] Dev vs production configuration — assert minimal committed defaults and env-var-over-file precedence

*Migrated from `openspec/specs/configuration/spec.md` during the OpenSpec → ArggonManager governance migration (2026-09-16); retired OpenSpec tree archived under `backup/2026-09-16/openspec/`.*
