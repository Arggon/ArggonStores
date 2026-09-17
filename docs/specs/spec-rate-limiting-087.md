---
spec_id: rate-limiting-087
title: Rate Limiting
status: implemented
created: 2026-09-16
---

# Spec: Rate Limiting (rate-limiting-087)

## Purpose

The public API surface accepts anonymous traffic: login, store registration, MercadoPago preference creation, cart creation, storefront order creation, and anonymous catalog reads. Every one of those is an abuse vector (credential brute force, store/cart/order flooding, stock pressure via orders). This capability bounds each of them with .NET's built-in `System.Threading.RateLimiting` middleware, partitioned by client IP (or, for storefront payment preferences, by the validated order token), with every limit configurable and rejections carrying a `Retry-After` hint.

Per-IP partitioning bounds what a single source can do; it is a known, accepted limitation that sources with many rotating addresses (botnet, fast IPv6 rotation) each get their own budget and are not otherwise throttled — there is no CAPTCHA or proof-of-work challenge behind the limiter (OWASP API Security Top 10, API4: Unrestricted Resource Consumption). Because the budget is per source address, a deployment whose clients all resolve to one address (a reverse proxy or ingress that is not configured as a trusted proxy) collapses into a single global partition; the API therefore refuses to start outside Development without trusted proxies configured, unless the deployment explicitly acknowledges direct exposure.

_Absorbs `storefront-order-rate-limiting-122` (storefront order rate limiting), consolidated 2026-09-16._

_Migrated from `openspec/specs/rate-limiting/spec.md` (2026-09-16)._

## Synopsis

The rate-limited endpoints SHALL each be bound to a named policy: `LoginPolicy` (5 requests per 15-minute fixed window, `RateLimiting:Login`), `RegisterPolicy` (10 per 15-minute fixed window, `RateLimiting:Register`), `PaymentPreferencePolicy` (30 per 15-minute fixed window, `RateLimiting:PaymentPreference`), `CartPolicy` (60 per 15-minute fixed window, `RateLimiting:Cart`), `OrderPolicy` (10 per 60-second sliding window, `RateLimiting:Order`), `PublicReadPolicy` (100 per 60-second sliding window shared by the anonymous reads, `RateLimiting:PublicRead`), `WebhookPolicy` (a deliberately generous 100 per 60-second sliding window on the anonymous MercadoPago webhook, `RateLimiting:Webhook`), and `StorefrontPaymentPreferencePolicy` (chained per-token 10 per 60 seconds plus per-IP 30 per 15 minutes, `RateLimiting:StorefrontPaymentPreference:Token|Ip`). All partitions SHALL be keyed on the client IP as resolved by Forwarded Headers Middleware with explicit trusted proxies only. Every rejection SHALL return `429 Too Many Requests` with a `Retry-After` header and a JSON body containing a human-readable Spanish wait-time `error` message. Invalid requests (validation or model-binding failures) SHALL still consume budget, so malformed payloads cannot bypass a limit.

## Acceptance criteria

### Requirement: Login endpoint rate limited
The `/api/auth/login` endpoint SHALL be rate limited to prevent brute force attacks.

#### Scenario: Login rate limit applied per IP
- **WHEN** more than 5 login requests are made from the same IP address within a 15-minute window
- **THEN** the 6th request SHALL receive a `429 Too Many Requests` response

#### Scenario: Rate limit response includes error message
- **WHEN** a request is rate limited
- **THEN** the response SHALL have status `429 Too Many Requests`
- **AND** the response body SHALL contain an `error` message stating that too many attempts were made and indicating the remaining wait time in human-readable form (e.g., "en 15 minutos", "en 45 segundos")
- **AND** the response SHALL include a `Retry-After` header with remaining seconds

#### Scenario: Client shows rate-limit message on 429
- **WHEN** the login page receives a `429` response (via `ApiException`)
- **THEN** the error message from the server SHALL be displayed to the user as-is

#### Scenario: Rate limit resets after window
- **WHEN** 15 minutes have passed since the first failed login attempt
- **THEN** the rate limit counter SHALL reset for that IP
- **AND** subsequent login requests SHALL be processed normally

#### Scenario: Successful logins count toward rate limit
- **WHEN** a user logs in successfully
- **THEN** that request SHALL count toward the 5-attempt limit
- **AND** 5 rapid successful logins from the same IP SHALL trigger rate limiting

### Requirement: Rate limiting middleware registered
The system SHALL use .NET 10's built-in `System.Threading.RateLimiting`.

#### Scenario: Rate limiting middleware in pipeline
- **WHEN** the application starts
- **THEN** `AddRateLimiter` SHALL be registered in the service collection
- **AND** `UseRateLimiter` SHALL be in the middleware pipeline
- **AND** it SHALL be positioned after `UseCors` and before `UseAuthentication`

#### Scenario: Login policy uses FixedWindowLimiter
- **WHEN** the application starts
- **THEN** a `FixedWindowLimiter` named `"LoginPolicy"` SHALL be configured
- **AND** it SHALL allow 5 permits per 15-minute window
- **AND** it SHALL have zero queue length

### Requirement: Rate limiting configurable
Rate limiting parameters SHALL be configurable via `appsettings.json`.

#### Scenario: Rate limit values read from config
- **WHEN** the application starts
- **THEN** `PermitLimit` and window (`WindowSeconds` or `WindowMinutes`) SHALL be read from the `RateLimiting:Login` configuration section
- **AND** they SHALL default to 5 permits and 15 minutes respectively if not configured

### Requirement: Rate limiting scoped to the listed endpoints
The rate limit policies SHALL apply to the `/api/auth/login`, `/api/stores/register`, `/api/sales/payment-preference`, `/api/storefront/carts` (cart creation), and `/api/storefront/orders` (order creation) endpoints. A shared public read policy SHALL additionally apply to the anonymous read endpoints: `/api/storefront/products`, `/api/storefront/products/{id}`, `/api/storefront/categories`, `/api/storefront/carts/{id}`, `/api/storefront/orders/status`, `/api/public/stores`, `/api/public/stores/{subdomain}`, and `/api/marketplace/search`. The anonymous MercadoPago webhook endpoint (`POST /api/webhooks/mercadopago`) SHALL be covered by its own WebhookPolicy (see below).

#### Scenario: Other endpoints not rate limited
- **WHEN** a request is made to any endpoint other than the ones listed in this requirement (including `/api/storefront/orders/{orderId}/payment-preference`, which is covered by its own storefront policy)
- **THEN** it SHALL NOT be subject to any of the policies listed in this requirement

#### Scenario: Public store detail is rate limited
- **WHEN** an anonymous client sends requests to `GET /api/public/stores/{subdomain}` beyond the public read limit within the configured window
- **THEN** further requests receive `429 Too Many Requests`

#### Scenario: Write policies keep their own budgets
- **WHEN** the public read policy is added
- **THEN** the login, register, payment-preference, cart creation, and order creation policies keep their existing limits and windows

### Requirement: Store registration endpoint rate limited

The `POST /api/stores/register` endpoint SHALL be rate limited per IP address to prevent store creation abuse.

#### Scenario: Register rate limit applied per IP

- **WHEN** more than 10 register requests are made from the same IP address within the 15-minute window
- **THEN** the next request SHALL receive a `429 Too Many Requests` response

#### Scenario: Rate limited register response includes Retry-After

- **WHEN** a register request is rate limited
- **THEN** the response SHALL have status `429 Too Many Requests`
- **AND** the response SHALL include a `Retry-After` header with the remaining seconds

#### Scenario: Register rate limit resets after window

- **WHEN** the configured window has elapsed since the first rate-limited register request
- **THEN** the rate limit counter SHALL reset for that IP
- **AND** subsequent register requests SHALL be processed normally

#### Scenario: Rate limit partition is the client IP

- **WHEN** a register request arrives
- **THEN** the rate limit partition SHALL be keyed on the client IP address
- **AND** it SHALL NOT be keyed on request-controlled values such as subdomain or owner username

#### Scenario: Invalid registration payloads consume budget

- **WHEN** register requests are rejected with `400 Bad Request` by input validation
- **THEN** those requests SHALL still count toward the register policy limit

### Requirement: Registration input validated

The store registration flow SHALL validate the subdomain and owner contact format before creating a store.

#### Scenario: Invalid subdomain rejected

- **WHEN** a register request contains a subdomain with characters outside `[a-z0-9-]` or with invalid length or consecutive/misplaced hyphens
- **THEN** the response SHALL be `400 Bad Request`
- **AND** no store SHALL be created

#### Scenario: Invalid owner email rejected

- **WHEN** a register request contains an owner email that is not a valid email address
- **THEN** the response SHALL be `400 Bad Request`
- **AND** no user SHALL be created

#### Scenario: Duplicate subdomain or username rejected

- **WHEN** a register request carries a subdomain or owner username that already exists
- **THEN** the response SHALL be `400 Bad Request` with a descriptive validation message
- **AND** no store or user SHALL be created

#### Scenario: Valid registration succeeds

- **WHEN** a register request contains a valid subdomain, valid email, and unique subdomain/username
- **THEN** the response SHALL be `201 Created`
- **AND** the store and its owner user SHALL be created

### Requirement: Payment preference endpoint rate limited
`POST /api/sales/payment-preference` SHALL be rate limited per IP address to prevent abuse of MercadoPago preference creation.

#### Scenario: Payment preference rate limit applied per IP
- **WHEN** more than 30 payment-preference requests are made from the same IP address within the 15-minute window
- **THEN** the next request SHALL receive a `429 Too Many Requests` response
- **AND** the response SHALL include a `Retry-After` header with the remaining seconds

#### Scenario: Payment preference rate limit reads config
- **WHEN** the application starts
- **THEN** `PermitLimit` and `WindowMinutes` SHALL be read from the `RateLimiting:PaymentPreference` configuration section
- **AND** they SHALL default to 30 and 15 respectively if not configured

### Requirement: Cart creation endpoint rate limited
Cart creation on `/api/storefront/carts` SHALL be rate limited per IP address to prevent cart spam.

#### Scenario: Cart creation rate limit applied per IP
- **WHEN** more than 60 cart creation requests are made from the same IP address within the 15-minute window
- **THEN** the next request SHALL receive a `429 Too Many Requests` response
- **AND** the response SHALL include a `Retry-After` header with the remaining seconds

#### Scenario: Cart creation rate limit reads config
- **WHEN** the application starts
- **THEN** `PermitLimit` and `WindowMinutes` SHALL be read from the `RateLimiting:Cart` configuration section
- **AND** they SHALL default to 60 and 15 respectively if not configured

### Requirement: Client IP resolved behind proxies
The rate-limit partition key SHALL resolve the client IP through the Forwarded Headers Middleware configured with explicit trusted proxies (`KnownProxies`/`KnownNetworks`), falling back to `RemoteIpAddress` when no trusted proxy is involved. Request-controlled headers from untrusted sources SHALL NOT influence the partition key.

#### Scenario: Partition key uses forwarded client IP from trusted proxy
- **WHEN** a rate-limited request arrives through a configured trusted proxy that sets `X-Forwarded-For`
- **THEN** the rate-limit partition SHALL be keyed on the client IP as resolved by the Forwarded Headers Middleware from that trusted proxy's value
- **AND** it SHALL NOT be keyed on `RemoteIpAddress` (the proxy address)

#### Scenario: Forwarded header from untrusted source is ignored
- **WHEN** a rate-limited request carries an `X-Forwarded-For` header but does not come from a configured trusted proxy or network
- **THEN** the header value SHALL NOT be used as the rate-limit partition key
- **AND** the partition SHALL be keyed on `RemoteIpAddress`, so spoofed headers cannot obtain a fresh partition

#### Scenario: Fallback when no forwarded header
- **WHEN** a rate-limited request has no `X-Forwarded-For` header
- **THEN** the rate-limit partition SHALL be keyed on `RemoteIpAddress`
- **AND** it SHALL NOT be keyed on request-controlled values such as subdomain or owner username

#### Scenario: Startup fails without trusted proxies outside Development
- **GIVEN** a non-Development environment with no `ForwardedHeaders:KnownProxies`/`KnownNetworks` configured
- **WHEN** the application starts and `ForwardedHeaders:AllowMissingKnownProxies` is not enabled
- **THEN** startup SHALL fail with an error explaining that every client would share one rate-limit partition and how to configure trusted proxies
- **AND** a deployment that is intentionally direct-exposed SHALL start when `ForwardedHeaders:AllowMissingKnownProxies` is `true`

#### Scenario: Development starts with a warning when no trusted proxies are configured
- **GIVEN** the Development environment with no trusted proxies configured
- **WHEN** the application starts
- **THEN** startup SHALL succeed and a warning SHALL be logged

### Requirement: Anonymous public reads rate limited per client IP
The anonymous storefront, public stores, and marketplace search read endpoints SHALL be rate limited by a single shared policy partitioned per client IP address, with a configurable permit limit and window (defaulting to 100 requests per 60 seconds, sliding window). Rejections SHALL use `429 Too Many Requests` with a `Retry-After` header and a rejection body consistent with the existing rate limit rejections.

#### Scenario: Read limit applied per IP
- **WHEN** more than the configured number of read requests arrive from the same client IP within the configured window
- **THEN** the next request from that IP receives `429 Too Many Requests`

#### Scenario: Other clients are unaffected
- **WHEN** one client IP is rejected for exceeding the read limit
- **THEN** requests from other client IPs continue to be processed normally

#### Scenario: Rejection includes Retry-After
- **WHEN** a read request is rejected by the public read policy
- **THEN** the response includes a `Retry-After` header with the remaining seconds

#### Scenario: Limits read from configuration
- **WHEN** the application starts
- **THEN** the permit limit and window of the public read policy are read from the `RateLimiting:PublicRead` configuration section
- **AND** they default to 100 requests per 60 seconds if not configured

#### Scenario: Expired requests stop counting
- **WHEN** the configured window has elapsed since earlier read requests from an IP
- **THEN** those requests no longer count against the limit
- **AND** new requests from that IP are processed normally

### Requirement: Storefront order creation rate limited
`POST /api/storefront/orders` SHALL be rate limited per client IP address (10 requests per 60-second sliding window by default) to prevent unauthenticated order-creation abuse (stock pressure and orders-table flooding).

#### Scenario: Order creation rate limit applied per IP
- **WHEN** more than 10 order creation requests are made from the same client IP within the 60-second window
- **THEN** the next request SHALL receive a `429 Too Many Requests` response

#### Scenario: Rate limited order creation response includes Retry-After
- **WHEN** an order creation request is rate limited
- **THEN** the response SHALL include a `Retry-After` header with the remaining seconds
- **AND** the response body SHALL contain an `error` message consistent with the existing rate-limit rejection body

#### Scenario: Order creation rate limit reads config
- **WHEN** the application starts
- **THEN** the order creation limits SHALL be read from the `RateLimiting:Order` configuration section
- **AND** they SHALL default to 10 requests per 60 seconds if not configured

#### Scenario: Order creation limit resets after window
- **WHEN** the configured window has elapsed since the earliest limited request
- **THEN** the counter SHALL reset for that client IP
- **AND** subsequent order creation requests SHALL be processed normally

#### Scenario: Invalid requests count toward the limit
- **WHEN** order creation requests fail validation (e.g., unknown subdomain) or model binding
- **THEN** those requests SHALL still count toward the rate limit
- **AND** an attacker SHALL NOT be able to bypass the limit by sending malformed payloads

### Requirement: Storefront payment preference rate limited per order token
`POST /api/storefront/orders/{orderId}/payment-preference` on the storefront SHALL be rate limited, partitioned by the validated order token when one is presented, falling back to the client IP otherwise. The chained limiter enforces both the per-token window (10 per 60 seconds, `RateLimiting:StorefrontPaymentPreference:Token`) and the per-IP window (30 per 15 minutes, `RateLimiting:StorefrontPaymentPreference:Ip`). Raw, unvalidated header values SHALL never create partitions; only tokens that resolve to an existing order become a partition key. (The POS `POST /api/sales/payment-preference` policy above remains a distinct endpoint with its own per-IP policy.)

#### Scenario: Valid token partitions independently of IP
- **WHEN** payment-preference requests present a valid order token
- **THEN** the rate-limit partition SHALL be keyed on that token identity
- **AND** legitimate buyers sharing a NAT/egress IP SHALL NOT be blocked by each other's requests

#### Scenario: No valid token falls back to client IP
- **WHEN** payment-preference requests arrive without a valid order token
- **THEN** the rate-limit partition SHALL be keyed on the client IP
- **AND** the requests SHALL be rejected with `400` by the endpoint's token validation regardless of rate-limit outcome

#### Scenario: Combined limit applies
- **WHEN** either the token-partitioned limit or the IP-partitioned limit is exhausted
- **THEN** further payment-preference requests SHALL receive `429 Too Many Requests` with a `Retry-After` header
- **AND** a client cycling many valid tokens is still capped by its IP budget

#### Scenario: Rejection reports the rejecting limiter's window
- **WHEN** the per-IP limit rejects a request that also presented a valid order token
- **THEN** the `Retry-After` value SHALL reflect the per-IP window's remaining time (from the rejecting limiter's lease metadata), not the per-token window

#### Scenario: Invalid token validation results are cached briefly
- **WHEN** payment-preference requests present an order token that does not resolve to an existing order
- **THEN** the negative resolution SHALL be cached for a short TTL so repeated invalid tokens do not query the database on every request
- **AND** while the negative entry is cached, a request presenting that token SHALL still be processed by the endpoint (its token check runs after the limiter) and SHALL only be budgeted by its client-IP partition

### Requirement: MercadoPago webhook endpoint rate limited
The anonymous `POST /api/webhooks/mercadopago` endpoint SHALL be rate limited per client IP with a deliberately generous sliding-window budget (100 requests per 60 seconds by default, `RateLimiting:Webhook`). The budget SHALL be high enough that legitimate MercadoPago re-deliveries and retry storms are never rejected, so payment reconciliation is not disturbed; floods from a single IP SHALL be rejected with `429 Too Many Requests` and the provider re-delivers later. Signature validation SHALL remain the primary defense: passing the limiter does not exempt a request from the HMAC signature check.

#### Scenario: Legitimate retries stay under the limit
- **WHEN** MercadoPago re-delivers payment notifications for the same or different payments within the window
- **THEN** those deliveries SHALL be accepted with `200 OK` and SHALL NOT be rate limited

#### Scenario: Flood from one IP is limited
- **WHEN** more than the configured number of webhook requests arrive from the same client IP within the 60-second window
- **THEN** the next request SHALL receive a `429 Too Many Requests` response
- **AND** the response SHALL include a `Retry-After` header and a rejection body consistent with the existing rate limit rejections

#### Scenario: Partitions are per client IP
- **WHEN** one client IP exhausts the webhook budget
- **THEN** webhook deliveries from other client IPs SHALL continue to be processed normally

#### Scenario: Webhook limits read from configuration
- **WHEN** the application starts
- **THEN** the permit limit and window SHALL be read from the `RateLimiting:Webhook` configuration section
- **AND** they SHALL default to 100 requests per 60 seconds if not configured

#### Scenario: Signature validation remains the primary defense
- **WHEN** a webhook request passes the rate limiter
- **THEN** it SHALL still be subject to the webhook signature validation
- **AND** a request with an invalid or missing signature SHALL be rejected with `403 Forbidden` regardless of the limiter outcome

### Verification checklist

- [ ] Login endpoint rate limited — scenarios below stay green
- [ ] Rate limiting middleware registered — scenarios below stay green
- [ ] Rate limiting configurable — scenarios below stay green
- [ ] Rate limiting scoped to the listed endpoints — scenarios below stay green
- [ ] Store registration endpoint rate limited — scenarios below stay green
- [ ] Registration input validated — scenarios below stay green
- [ ] Payment preference endpoint rate limited — scenarios below stay green
- [ ] Cart creation endpoint rate limited — scenarios below stay green
- [ ] Client IP resolved behind proxies — scenarios below stay green
- [ ] Anonymous public reads rate limited per client IP — scenarios below stay green
- [ ] Storefront order creation rate limited — scenarios below stay green
- [ ] Storefront payment preference rate limited per order token — scenarios below stay green
- [ ] MercadoPago webhook endpoint rate limited — scenarios below stay green
