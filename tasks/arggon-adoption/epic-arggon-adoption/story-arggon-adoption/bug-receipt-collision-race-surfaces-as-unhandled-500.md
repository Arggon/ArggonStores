---
type: bug
status: in_progress
id: bug-receipt-collision-race-surfaces-as-unhandled-500
title: Receipt collision race surfaces as unhandled 500
assignee: Arggon
branch: fix/bug-receipt-collision-race-surfaces-as-unhandled-500
parent: story-arggon-adoption
labels: []
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T22:16:45.125Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-bug-receipt-collision-race-surfaces-as-unhandled-500
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/bug-receipt-collision-race-surfaces-as-unhandled-500.md
  Leaves live only under a story. id is the filename stem: bug-receipt-collision-race-surfaces-as-unhandled-500.
  CLI `arggon create bug receipt-collision-race-surfaces-as-unhandled-500` adds the bug- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Receipt collision race surfaces as unhandled 500

## Context

Receipt numbering is COUNT-based (`GetDailyReceiptCountAsync + 1`). Inventory row locks serialize same-product sales, but same-store sales on different products are not serialized, so two concurrent sales can compute the same receipt number; the loser hits the `(StoreId, ReceiptNumber)` unique index (SQLSTATE 23505) and, before this fix, surfaced as an unhandled 500 (debt note at `SaleService.cs` receipt allocation; `spec-receipt-count-query-088`).

## Acceptance

- [x] Unique-violation (SQLSTATE 23505 via `IDbExceptionInspector`, no message-text matching) during sale creation triggers a bounded retry (3 attempts) that re-reads the receipt count inside a fresh transaction attempt; tracked-but-never-persisted entities are cleared via `IUnitOfWork.ClearChangeTracker()` before each retry.
- [x] After retry exhaustion the failure surfaces as typed `ReceiptNumberConflictException` (Domain.Exceptions) — not a raw `DbUpdateException` — and `SalesController` maps it to HTTP 409 Conflict on both `POST /api/sales` and the card-payment sale path.
- [x] Integration test (`ReceiptCollisionPostgreSqlTests`, real PostgreSQL): pre-committed colliding receipt → sale succeeds with bumped `-0002` receipt, no duplicate rows; exhausted retries → 409, not 500.
- [x] Unit tests in `SaleServiceReceiptNumberUnitTests`: collision-then-success (single `ClearChangeTracker`, count re-read), exhaustion → `ReceiptNumberConflictException`, non-unique `DbUpdateException` neither retried nor mapped.
- [x] Per-store DB sequence (atomic numbering) intentionally NOT adopted — noted in PR body as the long-term option.
- [x] `dotnet build` green; full `ArggonStores.Api.Tests` suite (993) and `ArggonStores.Web.Tests` (845) green.

## Notes

### 2026-09-16 @Arggon
Origen: ola W03 (task-refactor-specs-w03-api-data-contracts, PR #92). Carrera de número de recibo misma tienda (productos distintos) pega el unique index y sube como 500 no manejado — deuda ya anotada en `SaleService.cs:172`. `spec-receipt-count-query-088` documenta el comportamiento real. Mitigar: catch → 409 con reintento de numeración, o asignación atómica (secuencia por tienda).

### 2026-09-16 @Arggon
Review verdict (coordinator): APPROVED. PR #117: reintento acotado (3 intentos transaccionales, re-lectura de GetDailyReceiptCountAsync, ClearChangeTracker entre intentos vía IUnitOfWork), detección por SQLSTATE 23505 vía IDbExceptionInspector (sin matching de mensajes, per spec 092), agotamiento → ReceiptNumberConflictException → 409 en ambas rutas de venta. Tests PostgreSQL de colisión y agotamiento. 993/993 Api.Tests. Secuencia por tienda queda anotada como opción de largo plazo. Deuda relacionada reportada: CreateSaleFromOrderAsync asigna recibo no transaccional (fuera de alcance).
