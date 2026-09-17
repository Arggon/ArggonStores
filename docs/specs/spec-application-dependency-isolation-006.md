---
spec_id: application-dependency-isolation-006
title: Application Dependency Isolation
status: implemented
created: 2026-09-16
---

# Spec: Application Dependency Isolation (application-dependency-isolation-006)

## Purpose

The `ArggonStores.Application` layer holds the business rules of the POS and storefront. If it depends on infrastructure capabilities (password hashing, JWT issuance, refresh-token persistence, the MercadoPago SDK, `IConfiguration`), those rules become untestable without real infrastructure and the layer couples to vendor SDKs. This spec scopes the dependency direction: Application defines abstractions; Infrastructure implements them; nothing infrastructural leaks into Application. The invariant is enforced structurally (package references and constructor signatures), not by convention alone.

*Provenance: migrated from `openspec/specs/application-dependency-isolation/spec.md` during the OpenSpec → ArggonManager governance migration (2026-09-16).*

## Synopsis

The `ArggonStores.Application` project SHALL NOT reference packages that provide infrastructure capabilities (`BCrypt.Net-Next`, `mercadopago-sdk`, `Microsoft.Extensions.Configuration.Abstractions`, `System.IdentityModel.Tokens.Jwt`, `Microsoft.IdentityModel.Tokens`). Every Application service consumes password hashing, access-token generation, refresh-token lifecycle, and MercadoPago interactions exclusively through Application-defined interfaces (`IPasswordHasher`, `ITokenGenerator`, `IRefreshTokenService`, `IMercadoPagoGateway`) whose implementations live in the Infrastructure layer. No Application service constructor takes `IConfiguration`, an SDK client class, or a concrete Application service — only Application/Domain interfaces or plain configuration POCOs. When a login, store creation, checkout, or POS card payment runs, the SDK and crypto calls originate in Infrastructure implementations while Application services orchestrate business rules only.

## Acceptance criteria

### Requirement: Application has no infrastructure packages

The `ArggonStores.Application` project SHALL NOT reference packages that provide infrastructure capabilities, specifically `BCrypt.Net-Next`, `mercadopago-sdk`, `Microsoft.Extensions.Configuration.Abstractions`, `System.IdentityModel.Tokens.Jwt`, or `Microsoft.IdentityModel.Tokens`.

#### Scenario: Inspect Application package references
- **WHEN** a developer inspects the `<PackageReference>` entries in `ArggonStores.Application.csproj`
- **THEN** none SHALL match `BCrypt.Net-Next`, `mercadopago-sdk`, `Microsoft.Extensions.Configuration.Abstractions`, `System.IdentityModel.Tokens.Jwt`, or `Microsoft.IdentityModel.Tokens`

#### Scenario: Build after removing leaked packages
- **WHEN** the five infrastructure packages are removed from `ArggonStores.Application.csproj`
- **THEN** `dotnet build` SHALL succeed for the Application project and its dependents

#### Scenario: Leaked package today has no automated gate (known gap)
- **WHEN** an infrastructure package is re-added to `ArggonStores.Application.csproj` today
- **THEN** no automated check fails the build — the architecture test in `tests/ArggonStores.Api.Tests/Build/SharedProjectTests.cs` covers only `ArggonStores.Shared.csproj`, not the Application project
- **AND** the violation is detected only by code review until a gap task adds an Application-scoped package check

### Requirement: Application services depend only on interfaces
Every constructor dependency of a service in the `ArggonStores.Application` layer SHALL be an interface the Application or Domain layer defines, or a plain Domain configuration type. No service SHALL depend on an `IConfiguration`, on SDK client classes, or on a concrete Application service.

#### Scenario: verify no external concrete dependencies in services
- **WHEN** a developer scans the constructor parameters of all `ArggonStores.Application` services
- **THEN** no service SHALL inject `IConfiguration`, `PreferenceClient`, `PaymentClient`, or another concrete Application/Domain class except configuration POCOs

### Requirement: Password hashing behind an interface
Password hashing and verification used by Application authentication flow SHALL be delegated through the `IPasswordHasher` abstraction, whose implementation lives in the Infrastructure layer.

#### Scenario: login verifies password through hasher
- **WHEN** a login attempt is processed
- **THEN** password verification SHALL be performed by an `IPasswordHasher` implementation and not by BCrypt code inside the Application layer

#### Scenario: store password hashed through hasher
- **WHEN** a store owner password is set during store creation
- **THEN** the password SHALL be hashed via an `IPasswordHasher` implementation

### Requirement: JWT generation behind an interface
Access token generation SHALL be delegated through the `ITokenGenerator` interface, implemented in the Infrastructure layer, and the Application layer SHALL never emit JSON Web Tokens directly.

#### Scenario: login issues access token
- **WHEN** a user logs in successfully
- **THEN** the access token SHALL be produced by an `ITokenGenerator` implementation

### Requirement: Refresh token service has an interface
The refresh token lifecycle (issue, validate-and-rotate, revoke) SHALL be exposed through the `IRefreshTokenService` interface defined in the Application layer, with its implementation hosted in the Infrastructure layer.

#### Scenario: consumers depend on the interface
- **WHEN** any component consumes refresh-token behavior
- **THEN** it SHALL reference `IRefreshTokenService` and never the concrete Infrastructure implementation

### Requirement: MercadoPago SDK behind a gateway
The Application layer SHALL not reference MercadoPago SDK types. All MercadoPago interactions (payment preferences and card payments) SHALL be performed exclusively through the `IMercadoPagoGateway` interface, whose signature uses only Application/Domain types, implemented by an SDK-backed service in the Infrastructure layer.

#### Scenario: preference creation goes through the gateway
- **WHEN** a checkout creates a payment preference
- **THEN** the SDK calls SHALL originate in the `IMercadoPagoGateway` implementation and the Application service SHALL only orchestrate business rules

#### Scenario: card payment goes through the gateway
- **WHEN** a POS card payment is processed
- **THEN** the payment SDK calls SHALL be performed by an `IMercadoPagoGateway` implementation

### Verification checklist

- [ ] Application has no infrastructure packages — scenarios below stay green
- [ ] Application services depend only on interfaces — scenarios below stay green
- [ ] Password hashing behind an interface — scenarios below stay green
- [ ] JWT generation behind an interface — scenarios below stay green
- [ ] Refresh token service has an interface — scenarios below stay green
- [ ] MercadoPago SDK behind a gateway — scenarios below stay green

