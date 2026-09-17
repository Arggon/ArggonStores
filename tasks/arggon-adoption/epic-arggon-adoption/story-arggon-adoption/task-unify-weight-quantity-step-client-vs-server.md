---
type: task
status: in_progress
id: task-unify-weight-quantity-step-client-vs-server
title: Unify weight quantity step client vs server
assignee: Arggon
branch: feat/task-unify-weight-quantity-step-client-vs-server
parent: story-arggon-adoption
labels: []
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T02:21:40.922Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-unify-weight-quantity-step-client-vs-server
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-unify-weight-quantity-step-client-vs-server.md
  Leaves live only under a story. id is the filename stem: task-unify-weight-quantity-step-client-vs-server.
  CLI `arggon create task unify-weight-quantity-step-client-vs-server` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Unify weight quantity step client vs server

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] Canonical step constants (`CartItem.WeightQuantityStep` = 0.1, `CartItem.UnitQuantityStep` = 1) live in Shared; helpers `IsOnStep` / `SnapToStep` added.
- [x] Server enforces the step: CartService rejects weight quantities that are not exact multiples of 0.1 kg (replaces the ≤2-decimal-places rule); SaleService validates the same step for weight lines.
- [x] Client honors the step: QuantityStepper snaps typed input to the step (1.75 → 1.8), defaults to the shared constant; Cart, WeightEntryModal, StorefrontWeightModal, InventoryStockModal, ProductDetail reference the shared constants instead of literals.
- [x] Tests updated/added: CartService on-step/off-step theories, SaleService off-step rejection, stepper snap tests, cart-editing snap scenario; `dotnet build` green; Api.Tests 1035/1035 passed; Web.Tests green except the known 1-2-test load flake family (DebouncedSearch/OverlappingScan — pass isolated).
- [x] spec-server-cart-unit-type-095 updated to record the unified step rule.
- [x] 

## Notes

### 2026-09-16 @Arggon
Origen: ola W04 (PR #91). Divergencia menor documentada en `spec-server-cart-unit-type-095`: el cliente entra peso en pasos de 0.1 (`CartItem.QuantityStepFor`) pero `CartService` acepta cualquier peso de ≤2 decimales (0.05, 1.75...). Decidir si el server debe validar el step o es tolerancia intencional; la spec registra el comportamiento implementado.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #153: inventario honesto (server aceptaba cualquier 2-decimal, SaleService no validaba step, QuantityStepper step=any, 6+ literales hardcodeados) → canónico 0.1 kg en Shared (WeightQuantityStep/UnitQuantityStep + IsOnStep/SnapToStep), server valida múltiplos del step en CartService Y SaleService, stepper hace snap del input tipeado (1.75→1.8). Tightening justificado: la UI solo produce múltiplos de 0.1. Spec 095 actualizada. 1035/1035 Api.Tests. Follow-ups archivados: ReceiptService sigue aceptando 2-decimals arbitrarios en recepción, y WeightEntryModal sigue con input crudo.
