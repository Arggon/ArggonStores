---
spec_id: cors-config-039
title: CORS Config
status: implemented
created: 2026-09-16
---

# Spec: CORS Config (cors-config-039)

## Purpose

The storefront and POS are cross-origin WASM clients that must send credentials (session and antiforgery cookies) to the API, while the API deployed to production must not accept arbitrary origins. This spec owns the `ApiCors` policy contract: explicit, config-driven origin allowlists for real environments and a permissive any-origin mode restricted to Development and Testing.

## Synopsis

The `ApiCors` policy reads `Cors:AllowedOrigins` and applies `WithOrigins(...).AllowCredentials()` in non-development environments; an empty allowlist there throws `InvalidOperationException` at startup naming the required configuration key. When `Cors:AllowAnyOrigin` is `true` and the environment is Development or Testing, the policy accepts any origin via `SetIsOriginAllowed(_ => true)` combined with `AllowCredentials` (echoing the request origin, since `AllowAnyOrigin` cannot be combined with credentials). All modes allow any header and method. Origins are overridable via `Cors__AllowedOrigins__0` environment variables.

## Acceptance criteria

### Requirement: Config-driven allowed origins
CORS allowed origins SHALL be read from the `Cors:AllowedOrigins` configuration section, and the API SHALL refuse to start when the section is empty outside Development and Testing.

#### Scenario: Origins configured
- **WHEN** `Cors:AllowedOrigins` contains one or more origins
- **THEN** the CORS policy SHALL only allow credentialed requests from those origins

#### Scenario: No origins configured in production
- **WHEN** `Cors:AllowedOrigins` is empty and the environment is neither Development nor Testing
- **THEN** the application SHALL fail to start with `InvalidOperationException` naming `Cors:AllowedOrigins`

#### Scenario: No origins configured in development
- **WHEN** `Cors:AllowedOrigins` is empty and `AllowAnyOrigin` is `false` in Development
- **THEN** the application SHALL start, and cross-origin requests SHALL be rejected (no origin echoed)

### Requirement: Development/testing permissive mode
In Development and Testing environments, CORS SHALL allow any origin when `Cors:AllowAnyOrigin` is `true`, still permitting credentials.

#### Scenario: Any origin with credentials in development
- **WHEN** `Cors:AllowAnyOrigin` is `true` and the environment is Development or Testing
- **THEN** the CORS policy SHALL accept requests from any origin and SHALL allow credentials

#### Scenario: Permissive mode rejected in production
- **WHEN** `Cors:AllowAnyOrigin` is `true` but the environment is not Development or Testing
- **THEN** the policy SHALL ignore the flag and enforce the `Cors:AllowedOrigins` allowlist

### Requirement: Environment variable override
CORS settings SHALL be overridable via environment variables.

#### Scenario: Origins from env var
- **WHEN** `Cors__AllowedOrigins__0` environment variable is set
- **THEN** the CORS policy SHALL include that origin

### Verification checklist

- [ ] Config-driven allowed origins — configure origins and assert only those are accepted; empty section in Production aborts startup
- [ ] Development/testing permissive mode — enable `AllowAnyOrigin` in Dev/Testing and assert any-origin + credentials; assert the flag is ignored outside those environments
- [ ] Environment variable override — set `Cors__AllowedOrigins__0` and assert the origin is honored

*Migrated from `openspec/specs/cors-config/spec.md` during the OpenSpec → ArggonManager governance migration (2026-09-16); retired OpenSpec tree archived under `backup/2026-09-16/openspec/`.*
