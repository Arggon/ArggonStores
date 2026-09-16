---
spec_id: cors-config-039
title: CORS Config
status: implemented
created: 2026-09-16
---

# Spec: CORS Config (cors-config-039)

## Purpose

Define environment-aware CORS policy with configurable origins to support development flexibility and production security.

## Design

Migrated verbatim from `openspec/specs/cors-config/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`cors-config` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Config-driven allowed origins
CORS allowed origins SHALL be read from `Cors:AllowedOrigins` configuration section.

#### Scenario: Origins configured
- **WHEN** `Cors:AllowedOrigins` contains one or more origins
- **THEN** the CORS policy SHALL only allow requests from those origins

#### Scenario: No origins configured in production
- **WHEN** `Cors:AllowedOrigins` is empty and the environment is Production
- **THEN** the application SHALL fail to start with a clear error message

### Requirement: Development/testing permissive mode
In Development and Testing environments, CORS SHALL allow any origin when configured.

#### Scenario: AllowAnyOrigin in development
- **WHEN** `Cors:AllowAnyOrigin` is `true` and environment is Development
- **THEN** the CORS policy SHALL allow requests from any origin
- **WHEN** `Cors:AllowAnyOrigin` is `true` and environment is Testing
- **THEN** the CORS policy SHALL allow requests from any origin

### Requirement: Environment variable override
CORS settings SHALL be overridable via environment variables.

#### Scenario: Origins from env var
- **WHEN** `Cors__AllowedOrigins__0` environment variable is set
- **THEN** the CORS policy SHALL include that origin

### Verification checklist

- [ ] Config-driven allowed origins — scenarios below stay green
- [ ] Development/testing permissive mode — scenarios below stay green
- [ ] Environment variable override — scenarios below stay green

