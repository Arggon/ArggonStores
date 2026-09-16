---
spec_id: configuration-036
title: Configuration
status: implemented
created: 2026-09-16
---

# Spec: Configuration (configuration-036)

## Purpose

# Configuration

Requirements for migrating configuration from docker-compose/env vars to Aspire's injection model.

## Design

Migrated verbatim from `openspec/specs/configuration/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`configuration` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Connection String Injection
The API SHALL receive its PostgreSQL connection string via Aspire's environment injection.

#### Scenario: Connection string auto-injected
- **GIVEN** the AppHost references the Postgres database resource
- **WHEN** the API starts
- **THEN** `ConnectionStrings__DefaultConnection` is set with the correct Postgres connection string
- **AND** it is NOT hardcoded in `appsettings.json`

#### Scenario: No hardcoded Docker-era connection strings
- **GIVEN** `appsettings.json`
- **WHEN** I inspect the file
- **THEN** `ConnectionStrings__DefaultConnection` is absent or empty
- **AND** connection string comes solely from Aspire injection

#### Scenario: Credentials shape differs per mode
- **GIVEN** the API is started in development and deployed in production
- **WHEN** the injected connection string is inspected
- **THEN** in development it contains the container's generated credentials
- **AND** in production it contains no `Username`/`Password` values (Entra ID authentication)

### Requirement: API URL Injection
Frontend apps SHALL discover the API URL via Aspire's environment injection.

#### Scenario: Blazor reads API URL from env
- **GIVEN** the AppHost references the API
- **WHEN** the Blazor dev server starts
- **THEN** `ASPNETCORE_API_URL` (or equivalent) is set
- **AND** `Program.cs` sets `HttpClient.BaseAddress` from the injected URL

#### Scenario: No hardcoded localhost:5000 in frontend
- **GIVEN** the Blazor source code
- **WHEN** I search for `localhost:5000`
- **THEN** no hardcoded API URLs are found

### Requirement: Secret Preservation
Sensitive values SHALL remain in `.env` and not be committed to git.

#### Scenario: Secrets passed through from .env
- **GIVEN** `.env` contains `JWT_SECRET`, `MERCADOPAGO_ACCESS_TOKEN`, `MERCADOPAGO_WEBHOOK_SECRET`
- **WHEN** the API starts via Aspire
- **THEN** these values are available via `builder.Configuration`
- **AND** they are injected into the API process

#### Scenario: .env remains ignored
- **GIVEN** the repo
- **WHEN** I check `.gitignore`
- **THEN** `.env` is listed
- **AND** `.env` is NOT committed

### Requirement: Dev vs Production Config
Configuration SHALL support both dev (Aspire) and production deployment profiles.

#### Scenario: appsettings.json has minimal defaults
- **GIVEN** the API project
- **WHEN** I inspect `appsettings.json`
- **THEN** it contains only non-sensitive defaults (no connection strings, no secrets)

#### Scenario: Environment variables take precedence
- **GIVEN** both `appsettings.json` and environment variables exist
- **WHEN** the API reads configuration
- **THEN** environment variable values override file values

### Verification checklist

- [ ] Connection String Injection — scenarios below stay green
- [ ] API URL Injection — scenarios below stay green
- [ ] Secret Preservation — scenarios below stay green
- [ ] Dev vs Production Config — scenarios below stay green

