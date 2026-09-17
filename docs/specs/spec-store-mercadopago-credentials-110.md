---
spec_id: store-mercadopago-credentials-110
title: Store MercadoPago Credentials
status: implemented
created: 2026-09-16
---

# Spec: Store MercadoPago Credentials (store-mercadopago-credentials-110)

## Purpose

Each store settles its payments in its own MercadoPago account. Holding credentials per store — encrypted at rest, resolved per request, never exposed to clients — is what makes a shared deployment work as a multi-seller platform: payments, preferences, and webhooks always use the owning store's token, and a store that never configured MercadoPago simply has no card payments instead of failing in confusing ways.

_Migrated from `openspec/specs/store-mercadopago-credentials/spec.md` (2026-09-16)._

## Synopsis

Every store's `StoreSettings` SHALL carry optional MercadoPago credentials (AccessToken, PublicKey, test/production mode, CollectorId, OAuth RefreshToken); a store without them SHALL behave exactly as MercadoPago disabled. Credential secrets SHALL be encrypted before persistence and decrypted only in memory, SHALL be configurable only by a Manager of that store, and SHALL never be returned to clients — reads SHALL return masked values (`••••` plus the last 4 characters) or presence indicators. Credentials SHALL be acquired by manual entry or via the MercadoPago marketplace OAuth flow, where the authorization URL uses the static application `redirect_uri` and carries the storeId in the `state` parameter. At runtime the store's credentials SHALL be resolved per request — `StoreId` JWT claim for POS requests, `order.StoreId` for storefront requests — and passed to the SDK via per-request `RequestOptions.AccessToken`; the global static `MercadoPagoConfig.AccessToken` SHALL NOT be mutated.

## Acceptance criteria

### Requirement: Per-store MercadoPago credentials exist for every store

The system SHALL maintain optional MercadoPago credentials on each store's `StoreSettings` record: AccessToken, PublicKey, mode (test/production), CollectorId (`user_id`), and OAuth RefreshToken when the marketplace OAuth flow is used. The webhook secret is application-level (one per app, generated in Tus integraciones → Webhooks → Configurar notificaciones) and SHALL be the runtime fallback for stores without a per-store value. A store without configured credentials SHALL be treated exactly as MercadoPago disabled.

#### Scenario: Credentials absent by default

- **WHEN** a store is created and no Manager has configured MercadoPago
- **THEN** the store has no MercadoPago credentials
- **AND** the store behaves as MercadoPago disabled

#### Scenario: Credentials stored per store

- **WHEN** a Manager configures MercadoPago credentials for their store
- **THEN** those credentials are associated only with that store's `StoreSettings`
- **AND** no other store inherits or shares them

#### Scenario: Webhook secret falls back to the application secret

- **WHEN** the runtime validates a webhook signature for a store without a per-store webhook secret
- **THEN** the application-level webhook secret (configured platform-wide) is used
- **AND** a store's own webhook secret, when present, takes precedence

### Requirement: Credentials are encrypted at rest

The system SHALL encrypt MercadoPago credential values (AccessToken, WebhookSecret, OAuth RefreshToken) before persisting them and SHALL decrypt them only in memory for runtime use.

#### Scenario: Credentials persisted encrypted

- **WHEN** a store's MercadoPago credentials are saved
- **THEN** the stored values are encrypted (via the store credential protector)
- **AND** plaintext credentials are never written to storage or logs

#### Scenario: Encrypted values are usable at runtime

- **WHEN** the runtime needs the store's access token or webhook secret
- **THEN** the system decrypts the stored value in memory
- **AND** the plaintext is not persisted again

### Requirement: Credentials are configurable only by a Manager

Only a Manager of a store SHALL be able to configure or change that store's MercadoPago credentials. Non-managers SHALL NOT configure credentials, and no user SHALL configure another store's credentials.

#### Scenario: Manager configures credentials

- **WHEN** a Manager of a store saves MercadoPago credentials for their store
- **THEN** the credentials are persisted for that store
- **AND** a subsequent read returns the masked credential state

#### Scenario: Cashier cannot configure credentials

- **WHEN** a non-Manager user attempts to configure MercadoPago credentials
- **THEN** the request is denied

#### Scenario: Manager cannot configure another store's credentials

- **WHEN** a Manager of store A attempts to configure store B's MercadoPago credentials
- **THEN** the system denies the request with 403 Forbidden (per the `store-isolation-109` store scoping)
- **AND** store B's credentials are not modified

### Requirement: Credential secrets are never exposed to clients

The system SHALL NOT return MercadoPago credential secrets (AccessToken, WebhookSecret, OAuth RefreshToken) in any API response. Reads SHALL return masked values or presence indicators only.

#### Scenario: Reads return masked secrets

- **WHEN** an authorized user reads a store's settings or MercadoPago configuration
- **THEN** credential fields are returned masked (`••••` prefix plus at most the last 4 characters) or as configured/not-configured indicators
- **AND** no plaintext credential value is included in the response

#### Scenario: Client never receives a secret

- **WHEN** any endpoint responds to a client request
- **THEN** no AccessToken, WebhookSecret, or OAuth RefreshToken value is present in the response payload

### Requirement: Credentials are acquired by manual entry or marketplace OAuth

The system SHALL support two acquisition paths for a store's MercadoPago credentials: a Manager pasting the credentials manually, or the MercadoPago marketplace OAuth flow that creates an OAuth credential and returns a RefreshToken.

#### Scenario: Manual credential entry

- **WHEN** a Manager pastes AccessToken, PublicKey, and mode for the store
- **THEN** the credentials are validated, encrypted, and persisted for that store
- **AND** no webhook secret is requested (it is application-level, not obtainable by the seller)

#### Scenario: Marketplace OAuth acquisition

- **WHEN** a Manager completes the MercadoPago marketplace OAuth flow for the store
- **THEN** the system creates the OAuth credential for that store
- **AND** persists the RefreshToken for future rotation

#### Scenario: OAuth link identifies the store via the state parameter

- **WHEN** the system builds the seller authorization URL for a store
- **THEN** the URL uses the static application `redirect_uri` (matching exactly the app's registered Redirect URL, with no per-store placeholder)
- **AND** carries the storeId in the `state` parameter
- **AND** the callback resolves the store from `state`, never from a per-store `redirect_uri`
- **AND** a callback whose `state` is missing or not a valid store id SHALL be rejected without creating credentials

#### Scenario: OAuth refresh keeps credentials valid

- **WHEN** the store's access token expires or is due for rotation
- **THEN** the system refreshes it using the stored RefreshToken
- **AND** the updated token is persisted (re-encrypted) for that store

#### Scenario: Lapsed refresh token forces re-authorization

- **WHEN** the last successful OAuth rotation is older than the 180-day refresh-token lifetime
- **THEN** the credential is treated as lapsed
- **AND** the settings panel surfaces the re-authorization state instead of attempting refresh with a dead token

### Requirement: Runtime resolves the store's credentials per request

The system SHALL resolve the store's MercadoPago credentials from the request's store context: the `StoreId` JWT claim for POS requests and the `order.StoreId` for storefront requests.

#### Scenario: POS requests resolve by JWT store claim

- **WHEN** a POS card-payment or preference request arrives from a cashier of a store
- **THEN** the system resolves the store from the `StoreId` JWT claim
- **AND** uses that store's credentials for the operation

#### Scenario: Storefront requests resolve by order store

- **WHEN** a storefront payment or configuration request is made for an order
- **THEN** the system resolves the store from the order's `StoreId`
- **AND** uses that store's credentials for the operation

#### Scenario: Order without a store cannot create a preference

- **WHEN** a storefront payment request is made for an order with no associated store
- **THEN** the request fails with a validation error ("The order has no associated store; MercadoPago is not configured.")
- **AND** no MercadoPago payment or preference is created

### Requirement: Payments and preferences use per-request credentials

The system SHALL create MercadoPago payments and payment preferences using the resolved store's access token via per-request `RequestOptions.AccessToken`. The system SHALL NOT mutate the global static `MercadoPagoConfig.AccessToken` per request.

#### Scenario: Payment created with the store's token

- **WHEN** a card payment is created for a store with credentials
- **THEN** the SDK call passes that store's access token through `RequestOptions.AccessToken`
- **AND** the global static token is not mutated

#### Scenario: Concurrent stores never share a token

- **WHEN** two payments for different stores are processed concurrently
- **THEN** each request carries its own store's access token
- **AND** no race occurs on a shared global token

### Requirement: Store without credentials behaves as disabled

A store without configured MercadoPago credentials SHALL behave exactly as MercadoPago disabled: payment and preference endpoints respond 503, the card option is hidden, webhooks for that store are rejected, and readiness stays healthy.

#### Scenario: Payment endpoints reject for unconfigured store

- **WHEN** a card-payment or preference request is made for a store without credentials
- **THEN** the API responds 503 Service Unavailable
- **AND** no MercadoPago payment or preference is created

#### Scenario: Storefront preference failure stays generic

- **WHEN** a storefront payment-preference creation fails (validation or gateway error)
- **THEN** the anonymous client receives `400 Bad Request` with a generic client-safe message
- **AND** the detailed exception is logged server-side only

### Verification checklist

- [ ] Per-store MercadoPago credentials exist for every store — scenarios below stay green
- [ ] Credentials are encrypted at rest — scenarios below stay green
- [ ] Credentials are configurable only by a Manager — scenarios below stay green
- [ ] Credential secrets are never exposed to clients — scenarios below stay green
- [ ] Credentials are acquired by manual entry or marketplace OAuth — scenarios below stay green
- [ ] Runtime resolves the store's credentials per request — scenarios below stay green
- [ ] Payments and preferences use per-request credentials — scenarios below stay green
- [ ] Store without credentials behaves as disabled — scenarios below stay green
