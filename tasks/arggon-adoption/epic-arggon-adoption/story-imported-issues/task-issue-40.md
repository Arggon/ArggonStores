---
type: task
status: in_progress
id: task-issue-40
title: "issue #40: API: no devolver ex.Message a clientes anónimos en BadRequest"
assignee: Arggon
branch: feat/task-issue-40
parent: story-imported-issues
labels: [security]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T15:44:46.475Z"
issue: 40
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-40
---
Follow-up from the #287 code review (seguridad, LOW, preexistente).

`StorefrontController.CreatePaymentPreference` (y paths anónimos similares) devuelve `BadRequest(ex.Message)` con mensajes de excepciones internas (`DomainValidationException`, `InvalidOperationException`) a clientes no autenticados.

**Proposal:** mapear a mensajes genéricos aptos para el cliente y loguear el detalle server-side.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #40

## Acceptance

- [x] Anonymous storefront endpoints (`DeleteCart`, `CreateOrder`, `CreatePaymentPreference`) no longer return `ex.Message`; they return generic client-safe messages while the full exception detail stays server-side via `ILogger` (Warning).
- [x] Deliberate contract messages kept untouched: missing/invalid `X-Order-Token` and order-id-mismatch 400 bodies, subdomain-required 400, and unknown-store 404 (`spec-storefront-unknown-store-contract-126`), and cart stock-rejection ProblemDetails contract (`spec-controller-error-handling-038`).
- [x] Authenticated (staff-only) controllers that return `ex.Message` (Cash/Sales/Products/Categories/Stores, POS `UpdateOrderStatus`) intentionally unchanged — not anonymous paths; flagged as a potential follow-up hardening item.
- [x] Regression tests added (`StorefrontAnonymousErrorSanitizationTests`): paid-order and MercadoPago-gateway-failure 400 bodies are generic and contain no internal detail; empty-cart order creation returns the generic message; token-contract message preserved.
- [x] `dotnet build`, full `dotnet test tests/ArggonStores.Api.Tests` (965 passed), and `dotnet format --verify-no-changes` green.

### 2026-09-16 @Arggon
Verdict (code review, lead architect): **APPROVED**. Sanitización correcta en los paths anónimos (DeleteCart, CreateOrder, CreatePaymentPreference ×2 vía filtered catch), logging server-side preservado, mensajes fijos como constantes. El inventario de sitios keep-as-contract es razonable (X-Order-Token, unknown-store semantics, Register con DomainValidationException curados). 4 tests de integración nuevos (fixture Postgres real, asserts de ausencia de leak) + suite completa 965/965. Follow-up recomendado aceptado: fileo task para endurecer Register. Merge del PR #86.
