---
type: task
status: in_progress
id: task-add-already-in-cart-hint-on-product-detail-page
title: Add already-in-cart hint on product detail page
assignee: Arggon
branch: feat/task-add-already-in-cart-hint-on-product-detail-page
parent: story-imported-issues
labels: [blazor, ux]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T12:50:22.243Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-add-already-in-cart-hint-on-product-detail-page
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-add-already-in-cart-hint-on-product-detail-page.md
  Leaves live only under a story. id is the filename stem: task-add-already-in-cart-hint-on-product-detail-page.
  CLI `arggon create task add-already-in-cart-hint-on-product-detail-page` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Add already-in-cart hint on product detail page

## Context

Origin: review of PR #142 (task-issue-20). On the product detail page, when every
available unit of an in-stock product is already in the cart, the addable ceiling
(`MaxQuantity`) pins at 0 and the Agregar button disables with no visible reason.
The page must explain that state instead of leaving a silently disabled button.

## Acceptance

- [x] Product in stock with all available units already in the cart renders the hint "Ya está en tu carrito" (`data-testid="product-detail-in-cart-hint"`) near the stepper/button; the Agregar button stays disabled (prior review decision) and now has an explanation.
- [x] The hint does NOT render for plain out-of-stock (`InStock == false` keeps the Agotado chip) nor when the cart holds none of the product; a partially-in-cart product keeps the stepper enabled for the remainder (available − in-cart) and shows no hint.
- [x] In-cart quantity uses the shared `CartQuantityMath.SumQuantityFor` (unit-type filter, negative clamp, saturation) instead of a hand-rolled LINQ sum, matching Storefront.razor.cs `GetWeightMax`; a `StepperMax` guard (same as `StorefrontWeightModal`) keeps the stepper's `[Min, Max]` range valid when the ceiling is 0 (previously `Math.Clamp(min > max)` threw on typed commits in that state).
- [x] bUnit tests cover: fully-in-cart → hint + disabled add/increment; partially-in-cart → no hint + remainder addable; out-of-stock → Agotado without the hint.
- [x] Verify: `dotnet build` (0 errors) and `dotnet test tests/ArggonStores.Web.Tests` → 1068/1068 passed (8/8 in `ProductDetailPageTest`).

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #142 (task-issue-20). Si todo el stock disponible ya está en el carrito, el stepper del detalle llega a 0 y el botón Agregar se deshabilita sin explicación. Agregar hint (Ya está en tu carrito o similar) cuando quantity > MaxQuantity por esa causa.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #182: hint Ya esta en tu carrito (testid + tokens) condicionado a InStock && InCart>0 && Max<=0, distinguido de Agotado; boton disabled retenido por decision previa. DOS hardenings incluidos: InCartQuantity ahora usa CartQuantityMath.SumQuantityFor (no el LINQ manual) y StepperMax = Math.Max(MaxQuantity, Step) que arregla un ArgumentOutOfRangeException real cuando el techo era 0. 1068/1068. Notas: hint no live-refresh ante ediciones de otra pestana (aceptable); edge remainder-below-step preexistente sin hint (menor).
