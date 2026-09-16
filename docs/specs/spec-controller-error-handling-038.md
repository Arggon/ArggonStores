---
spec_id: controller-error-handling-038
title: Controller Error Handling
status: implemented
created: 2026-09-16
---

# Spec: Controller Error Handling (controller-error-handling-038)

## Purpose

# Controller Error Handling

Consistent REST semantics, observability, and automatic validation across all API controllers: business failures map to correct HTTP status codes instead of `200 OK` with success flags, every controller injects `ILogger<T>` and logs exceptions before returning 5xx, and DataAnnotations drive automatic `ModelState` validation (400) replacing manual checks.

## Design

Migrated verbatim from `openspec/specs/controller-error-handling/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`controller-error-handling` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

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
- **WHEN** MercadoPago is disabled in configuration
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
- **THEN** the exception SHALL be logged
- **AND** the response SHALL have status `500 Internal Server Error`
### Requirement: Insufficient stock returns 400 via typed domain validation error
The API SHALL map insufficient-stock failures to `400 Bad Request` based on the typed domain validation exception thrown by the sale service, and SHALL NOT depend on exception message text to identify the failure. Sale creation, sale voiding, and card payment SHALL share this single failure contract; a separate stock-conflict status (`409`) SHALL NOT be produced for POS stock operations.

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
`POST /api/storefront/carts` SHALL map a rejection caused by insufficient stock to an RFC 9457 ProblemDetails response (`Content-Type: application/problem+json`) with status `400 Bad Request`, carrying machine-readable extensions: `code` set to a stable identifier (`insufficient-stock`), plus `productId`, `availableQuantity`, and `requestedQuantity` when known. The response SHALL NOT collapse the error to a plain string body.

#### Scenario: Insufficient stock rejection shape
- **WHEN** a cart upsert is rejected because a requested quantity exceeds available stock
- **THEN** the response has status `400 Bad Request` and `Content-Type: application/problem+json`
- **AND** the body contains extensions `code = "insufficient-stock"`, `productId`, `availableQuantity`, and `requestedQuantity`
- **AND** the body `detail` carries the human-readable message

#### Scenario: Available quantity is reported
- **WHEN** the server rejects a cart line for insufficient stock and the available stock is known
- **THEN** the `availableQuantity` extension reflects the server-known available quantity, not a client-provided value

#### Scenario: Error code propagates end to end
- **WHEN** the cart service rejects an operation with a coded error
- **THEN** the HTTP mapping surfaces that code and its metadata in the ProblemDetails extensions rather than only the error description text

### Verification checklist

- [ ] Card payment business failures map to explicit status codes — scenarios below stay green
- [ ] Controllers log before returning 500 — scenarios below stay green
- [ ] Request DTOs validated automatically — scenarios below stay green
- [ ] Exceptions logged on error responses — scenarios below stay green
- [ ] Insufficient stock returns 400 via typed domain validation error — scenarios below stay green
- [ ] Storefront cart stock rejections return structured ProblemDetails — scenarios below stay green

