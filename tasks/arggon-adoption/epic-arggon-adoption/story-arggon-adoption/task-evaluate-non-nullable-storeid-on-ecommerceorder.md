---
type: task
status: in_progress
id: task-evaluate-non-nullable-storeid-on-ecommerceorder
title: Evaluate non-nullable StoreId on EcommerceOrder
assignee: Arggon
branch: feat/task-evaluate-non-nullable-storeid-on-ecommerceorder
parent: story-arggon-adoption
labels: [api, architectural-debt]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T21:16:37.077Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-evaluate-non-nullable-storeid-on-ecommerceorder
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-evaluate-non-nullable-storeid-on-ecommerceorder.md
  Leaves live only under a story. id is the filename stem: task-evaluate-non-nullable-storeid-on-ecommerceorder.
  CLI `arggon create task evaluate-non-nullable-storeid-on-ecommerceorder` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Evaluate non-nullable StoreId on EcommerceOrder

## Context

Handoff from PR #201 (task-evaluate-non-nullable-storeid-on-ecommercecart): `EcommerceOrder.StoreId` was still `Guid?` with the same `!.Value` smell in `OrderService`. This task applies the same analysis (creation paths, historical nulls) and either migrates to non-nullable or documents why nullable is correct.

## Acceptance

- [x] Creation-path analysis: the only production instantiation of `EcommerceOrder` is `OrderService.CreateOrderAsync`; the controller resolves the storefront subdomain to an active store (404 otherwise) and the service stamps `cart.StoreId` (non-nullable since PR #201). No other writer exists (no raw SQL, no seeder orders).
- [x] Historical-nulls analysis: migration-managed DBs start at InitialCreate (2026-04-29), which postdates store-scoped cart creation (31a19c78, 2026-04-28); order creation has always copied `cart.StoreId`, so no NULL-StoreId order can exist in any live DB. Belt-and-braces store validation on order creation landed 2026-05-06 (736fb519).
- [x] Decision: non-nullable + migration `MakeEcommerceOrderStoreIdRequired`. Unlike carts (disposable dead data), orders are business records — the migration RAISEs a distinctive error if a NULL row ever existed instead of deleting or backfilling it; no `Guid.Empty` backfill.
- [x] Compile-driven sweep: `EcommerceOrder.StoreId` `Guid?` → `Guid`; dead domain guards ("Order must be associated with a store to be paid.") removed from `TransitionTo`/`ApplyPaymentStatus`; null checks, `!.Value` and `HasValue`/`Guid.Empty` sites swept in `OrderService`, `SaleService.CreateSaleFromOrderAsync`, `PaymentService`, `StorefrontController.CreatePaymentPreference`, `CustomerAccountService`; `CustomerOrderDto.StoreId` `Guid?` → `Guid` (only order DTO exposing it; Blazor does not read it).
- [x] Tests: unrepresentable without-store tests removed/replaced; store-stamping regression already covered by `OrderServiceTests.CreateOrder_WithoutAuthentication_CreatesOrderWithoutCustomer` (asserts `storedOrder.StoreId == StoreId`); migration chain applied by every Testcontainers fixture. Api.Tests 1072 total, Web.Tests green locally.
- [x] Docs: `docs/specs/spec-domain-entities-049.md` updated — "order must be linked to a store to be paid" guard replaced by the structural "every order is store-scoped" requirement.

## Notes

### 2026-09-17 @Arggon
Origen: handoff de PR #201 (task-evaluate-non-nullable-storeid-on-ecommercecart). EcommerceOrder.StoreId es nullable con el mismo smell (!.Value en OrderService). Mismo analisis: rutas de creacion, posibilidad historica de nulls, migracion si aplica. El cart hermano quedo non-nullable con la migracion MakeEcommerceCartStoreIdRequired (PR #201).

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED - opcion (a) con una diferencia CORRECTA respecto al cart: las ordenes son registros de negocio, la migracion NUNCA borra - MakeEcommerceOrderStoreIdRequired LANZA una excepcion distintiva si existiera un NULL (humano decide) y sin backfill Guid.Empty falso. Investigacion: un solo path de creacion siempre store-scoped, NULLs historicos imposibles (InitialCreate posterior al scoping), CustomerOrderDto.StoreId Guid?->Guid (unico cambio de wire, additive-safe); dead guards removidos, 17 archivos. 1072 Api + 1299 Web. Gotcha documentado: rebuild antes de test tras migrations add (PendingModelChangesWarning).
