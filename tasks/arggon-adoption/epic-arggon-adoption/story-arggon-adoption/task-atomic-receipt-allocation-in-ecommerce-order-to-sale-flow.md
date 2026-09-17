---
type: task
status: in_progress
id: task-atomic-receipt-allocation-in-ecommerce-order-to-sale-flow
title: Atomic receipt allocation in ecommerce order-to-sale flow
assignee: Arggon
branch: feat/task-atomic-receipt-allocation-in-ecommerce-order-to-sale-flow
parent: story-arggon-adoption
labels: [reliability]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T07:47:10.889Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-atomic-receipt-allocation-in-ecommerce-order-to-sale-flow
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-atomic-receipt-allocation-in-ecommerce-order-to-sale-flow.md
  Leaves live only under a story. id is the filename stem: task-atomic-receipt-allocation-in-ecommerce-order-to-sale-flow.
  CLI `arggon create task atomic-receipt-allocation-in-ecommerce-order-to-sale-flow` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Atomic receipt allocation in ecommerce order-to-sale flow

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] Order→sale receipt allocation (UpdateOrderStatusAsync Paid path + UpdatePaymentStatusAsync Paid path in OrderService) uses the same bounded retry as the POS path: 3 transaction attempts, re-read GetDailyReceiptCountAsync, IUnitOfWork.ClearChangeTracker() between attempts, detection via IDbExceptionInspector (SQLSTATE 23505).
- [x] Retry exhaustion throws typed ReceiptNumberConflictException — never a raw DbUpdateException/500.
- [x] 409 mapping at the HTTP entry point: StorefrontController.UpdateOrderStatus catches ReceiptNumberConflictException → Conflict (mirrors SalesController). Webhook path (WebhookEventProcessor) classifies it as permanent failure (typed conflict is deliberately not transient); the provider retries webhooks naturally.
- [x] PostgreSQL collision tests: tests/ArggonStores.Api.Tests/Controllers/OrderReceiptCollisionPostgreSqlTests.cs (pre-committed colliding receipt → retry succeeds with bumped number, single stock deduction; exhausted retries → 409 not 500).
- [x] dotnet build green at root; full tests/ArggonStores.Api.Tests suite green (1051 passed).

## Notes

### 2026-09-16 @Arggon
Origen: review de PR #117 (bug-receipt-collision-race-surfaces-as-unhandled-500). CreateSaleFromOrderAsync (ecommerce order → sale) asigna número de recibo de forma NO transaccional; el fix de #117 cubrió solo el camino POS (SaleService). Si dos órdenes de la misma tienda se convierten concurrentemente, aplica la misma carrera de unique index. Evaluar mismo patrón de reintento + 409, o resolución atómica (secuencia por tienda) si se decide para ambos caminos.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #166: patron #117 aplicado a ambas rutas order->sale (UpdateOrderStatusAsync y UpdatePaymentStatusAsync transicion Paid); retry necesariamente mas ancho que POS (transaccion del caller sin anidacion soportada) con re-attach del grafo mutado via Update() tras ClearChangeTracker - load-bearing y documentado; 409 en StorefrontController.UpdateOrderStatus; webhook path: conflicto agotado ahora es fallo tipado PERMANENTE en vez de 500 clasificado transitorio - mas correcto (MP re-entrega), ojo en review. Test PostgreSQL de colision con deduccion de stock exactamente una vez. 1051/1051.
