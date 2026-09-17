---
spec_id: controller-error-handling-038
title: Controller Error Handling
status: implemented
created: 2026-09-16
---

# Spec: Controller Error Handling (controller-error-handling-038)

## Purpose

API controllers are the HTTP boundary of the application: business failures must map to correct HTTP status codes instead of `200 OK` with success flags, unhandled exceptions must never leak stack traces, and every failure must be observable. This spec owns that HTTP-boundary contract — status mapping, logging, and ProblemDetails shapes. The application-layer result contract these mappings consume is owned by `result-error-handling-092`; the client-side branching on the resulting status codes is owned by `api-client-error-handling-001`.

## Synopsis

Controllers translate application-layer failures into explicit HTTP responses: card-payment business failures return `422 Unprocessable Entity` as RFC 7807 ProblemDetails, insufficient stock throws a typed `InsufficientStockException` mapped to `400 Bad Request`, and a disabled payment provider returns `503 Service Unavailable`. Expected failures returned as coded `Error` results are mapped by a shared `ToActionResult` mapper: `Validation` → 400, `Conflict` → 409, `NotFound` → 404, anything else → 500, with coded 400s emitted as `application/problem+json` carrying machine-readable extensions. Every controller injects its own `ILogger<TController>` and logs exceptions at Warning before returning 4xx, and the global exception handler logs at Error and returns a `500` JSON body with a `traceId` and no stack trace. Request DTO validation is declarative via DataAnnotations, so invalid payloads are rejected with `400 Bad Request` by ASP.NET Core model validation without manual checks.

## Acceptance criteria

### Requirement: Card payment business failures map to explicit status codes
`POST /api/sales/card-payment` SHALL map each well-formed-but-failed payment to an explicit status code instead of `200 OK` with `Success = false`: gateway rejection or sale-creation failure → `422 Unprocessable Entity`, insufficient stock → `400 Bad Request`, disabled provider → `503 Service Unavailable`.

#### Scenario: Gateway rejects the payment
- **WHEN** the payment gateway rejects the card payment
- **THEN** the response SHALL have status `422 Unprocessable Entity`
- **AND** the response body SHALL be an RFC 7807 ProblemDetails whose `detail` carries the error message and whose extensions carry `paymentId` and `statusDetail` when available

#### Scenario: Sale cannot be created after payment
- **WHEN** the payment succeeds but the sale cannot be created (service returns no sale or throws a domain validation error)
- **THEN** the response SHALL have status `422 Unprocessable Entity`
- **AND** the response body SHALL be an RFC 7807 ProblemDetails whose `detail` carries the error message and whose extensions carry `paymentId` when available

#### Scenario: Insufficient stock returns 400
- **WHEN** the sale cannot be created because the available stock is below the requested quantity
- **THEN** the response SHALL have status `400 Bad Request`

#### Scenario: Provider disabled remains 503
- **WHEN** MercadoPago is disabled or the store has no resolvable credentials
- **THEN** the response SHALL have status `503 Service Unavailable`

### Requirement: Controllers log before returning 500
Every API controller SHALL inject `ILogger<TController>` and SHALL log the exception before returning a `5xx` response.

#### Scenario: Dashboard stats failure logs the exception
- **WHEN** an exception occurs while computing dashboard stats
- **THEN** the exception SHALL be logged with `ILogger<DashboardController>`
- **AND** the response SHALL have status `500 Internal Server Error`

#### Scenario: All controllers have a logger
- **WHEN** inspecting every controller in the API project
- **THEN** each controller SHALL inject its own `ILogger<TController>` instance

### Requirement: Request DTOs validated automatically
Request DTOs consumed by API controllers SHALL declare validation via DataAnnotations attributes so ASP.NET Core `ModelState` validation rejects invalid payloads with `400 Bad Request` without manual checks.

#### Scenario: Empty sale rejected automatically
- **WHEN** a request contains a sale with no items
- **THEN** the response SHALL have status `400 Bad Request`
- **AND** the response SHALL contain a `ModelState` validation error
- **AND** the controller SHALL NOT return a custom message for empty items

#### Scenario: Missing refresh token rejected automatically
- **WHEN** a refresh-token request omits the refresh token
- **THEN** the response SHALL have status `400 Bad Request`
- **AND** the response SHALL contain a `ModelState` validation error

#### Scenario: Card payment missing required fields rejected automatically
- **WHEN** a card payment request omits the token, payment method, or amount
- **THEN** the response SHALL have status `400 Bad Request`
- **AND** the response SHALL contain a `ModelState` validation error

#### Scenario: Cart without items rejected automatically
- **WHEN** a cart creation request contains no line items
- **THEN** the response SHALL have status `400 Bad Request`
- **AND** the response SHALL contain a `ModelState` validation error

### Requirement: Exceptions logged on error responses
Every API controller SHALL log exceptions in its catch blocks before returning an error response, and the global exception handler SHALL log the exception before returning a 500 response.

#### Scenario: Business validation failure logged
- **WHEN** a controller catches a domain validation exception and returns `400 Bad Request`
- **THEN** the exception SHALL be logged by the controller's `ILogger<TController>` at `Warning` level

#### Scenario: Unhandled exception logged before 500
- **WHEN** an unhandled exception reaches the global exception handler
- **THEN** the exception SHALL be logged at Error level with the request trace id
- **AND** the response SHALL have status `500 Internal Server Error`
- **AND** the body SHALL be a JSON object with `error`, `statusCode`, and `traceId`, containing no exception details

### Requirement: Insufficient stock returns 400 via typed domain validation error
The API SHALL map insufficient-stock failures to `400 Bad Request` based on the typed `InsufficientStockException` (a `DomainValidationException` subclass) thrown by the sale service, and SHALL NOT depend on exception message text to identify the failure. Sale creation, sale voiding, and card payment SHALL share this single failure contract; a separate stock-conflict status (`409`) SHALL NOT be produced for POS stock operations.

#### Scenario: Insufficient stock returns 400 via typed catch
- **WHEN** a POS sale creation, void, or card payment fails because the available stock is below the requested quantity
- **THEN** the sale service SHALL throw a typed domain validation exception
- **AND** `POST /api/sales`, `POST /api/sales/card-payment`, and `POST /api/sales/{id}/void` SHALL return `400 Bad Request`

#### Scenario: Message text changes do not break error mapping
- **WHEN** the wording of the insufficient-stock error message is changed
- **THEN** insufficient-stock responses SHALL continue to be mapped to `400 Bad Request`

#### Scenario: Error message still surfaced to the client
- **WHEN** an insufficient-stock failure occurs
- **THEN** the response body SHALL carry a descriptive message identifying the product that lacks stock

### Requirement: Storefront cart stock rejections return structured ProblemDetails
`POST /api/storefront/carts` SHALL map a rejection caused by insufficient stock to an RFC 9457 ProblemDetails response (`application/problem+json`) with status `400 Bad Request`, carrying machine-readable extensions: `code` set to a stable identifier (`insufficient-stock`), plus `productId`, `availableQuantity`, and `requestedQuantity` when known. The `availableQuantity` extension SHALL report the adjust-to value `min(available stock, requested quantity)` (task-issue-32) — the maximum quantity the rejected line can be set to — never a raw live-stock readout above what the caller's own request implies. The response SHALL NOT collapse the error to a plain string body.

> **Security trade-off (task-issue-32, recorded):** the insufficient-stock rejection fires only when the requested quantity exceeds the available stock, so the reported adjust-to value always equals the quantity the line can be adjusted to; the client's recovery action needs exactly that value and nothing more. The `min(available, requested)` contract bounds every disclosure at the caller's own requested quantity — a stock-sufficient request is accepted and discloses nothing. A probe that deliberately over-asks still learns the adjust-to value for that probe (which equals the live stock on this path); that residual is accepted and bounded by the endpoint's `CartPolicy` rate limit and the per-line quantity cap (`MaxQuantityPerLine`), and the bucketed alternative ("≤5") was rejected as a UX loss for the adjust-to recovery action. `availableQuantity` is contractually the adjust-to value, not a live-stock readout; consumers MUST NOT treat it as one.

#### Scenario: Insufficient stock rejection shape
- **WHEN** a cart upsert is rejected because a requested quantity exceeds available stock
- **THEN** the response has status `400 Bad Request` and a ProblemDetails body
- **AND** the body contains extensions `code = "insufficient-stock"`, `productId`, `availableQuantity`, and `requestedQuantity`
- **AND** the body `detail` carries the human-readable message

#### Scenario: Available quantity is the adjust-to value
- **WHEN** the server rejects a cart line for insufficient stock and the available stock is known
- **THEN** the `availableQuantity` extension reflects min(server-known available stock, requested quantity) — the adjust-to value, not a client-provided value and never a quantity above the requested one

#### Scenario: Request within stock is accepted and discloses nothing
- **WHEN** a cart upsert requests a quantity that the available stock covers (including exactly equal to it)
- **THEN** the upsert is accepted and no insufficient-stock rejection (and therefore no `availableQuantity` disclosure) exists

#### Scenario: Error code propagates end to end
- **WHEN** the cart service rejects an operation with a coded error result
- **THEN** the HTTP mapping surfaces that code and its metadata in the ProblemDetails extensions rather than only the error description text

#### Scenario: Non-coded validation errors keep the legacy body
- **WHEN** a validation error result carries no code or metadata
- **THEN** the response SHALL be a `400 Bad Request` with a plain-string body (backward-compatible shape)

### Requirement: Anonymous store registration surfaces only curated typed errors
`POST /api/stores/register` SHALL communicate every expected failure (missing or invalid fields, duplicate subdomain, duplicate owner username) as a coded `Error` result whose description is client-safe curated copy, mapped through the shared error mapper. The endpoint SHALL NOT catch and echo exception messages; any unexpected exception behind this anonymous endpoint SHALL be contained by the global exception handler's generic 500 body.

#### Scenario: Known validation failure keeps its curated copy
- **WHEN** a register request fails validation (including a duplicate subdomain or owner username, which stay `400` per the rate-limiting spec's registration contract)
- **THEN** the response SHALL be `400 Bad Request` carrying only the curated client-safe message for that failure

#### Scenario: Unexpected exception does not leak internal detail
- **WHEN** the registration service throws an exception that is not an expected validation failure
- **THEN** the response SHALL be the generic `500` body with `error`, `statusCode`, and `traceId`
- **AND** the body SHALL NOT contain the exception message or exception type

### Verification checklist

- [ ] Card payment business failures map to explicit status codes — exercise gateway rejection, sale-creation failure, insufficient stock, and disabled provider; assert 422/422/400/503 with ProblemDetails where specified
- [ ] Controllers log before returning 500 — force a dashboard failure; assert Error log and 500; audit all controllers for `ILogger<TController>`
- [ ] Request DTOs validated automatically — post payloads missing required fields; assert automatic 400 model validation errors
- [ ] Exceptions logged on error responses — assert Warning logs on 4xx catch paths and the global handler's Error log + sanitized 500 body
- [ ] Insufficient stock returns 400 via typed domain validation error — exercise sale create/void/card-payment against over-demand; assert typed-catch 400 independent of message text
- [ ] Storefront cart stock rejections return structured ProblemDetails — upsert a cart exceeding stock; assert `code`/`productId`/`availableQuantity` (the adjust-to value min(available, requested))/`requestedQuantity` extensions, acceptance for requests within or exactly at stock, and the legacy string body for non-coded errors
- [ ] Anonymous store registration surfaces only curated typed errors — force a validation failure and an unexpected service exception on `POST /api/stores/register`; assert the curated 400 copy and the sanitized generic 500 (StoresRegisterErrorSanitizationTests)

*Migrated from `openspec/specs/controller-error-handling/spec.md` during the OpenSpec → ArggonManager governance migration (2026-09-16); retired OpenSpec tree archived under `backup/2026-09-16/openspec/`.*
