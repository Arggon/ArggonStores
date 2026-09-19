---
type: task
status: in_progress
id: task-issue-455
title: "issue #455: Redesign Pedidos table to responsive card list for mobile"
assignee: SebaRomeroX
parent: story-imported-issues
labels: [phase-4, ui]
created: "2026-09-19"
updated: "2026-09-19"
claimed_at: "2026-09-19T04:46:54.575Z"
issue: 455
---
### Problem

The Pedidos (Orders) manager screen used a traditional HTML `<table>` layout that doesn't adapt well to smaller screens. On mobile devices, the table columns become cramped and difficult to read, requiring horizontal scrolling.

### Solution

Replaced the `<table>` with a responsive card grid using the existing `Card` design system component.

**New layout:**
- **Mobile**: Single column, cards stack vertically
- **Tablet**: 2-column grid
- **Desktop**: 3-column grid

Each card displays:
- Customer name (with truncation tooltip) + order token
- Total amount (prominent, right-aligned)
- Order status + payment status badges
- Created date
- Action buttons (same functionality as before)

### Changes

| File | Change |
|------|--------|
| `src/blazor/ArggonStores.Web/Pages/Orders.razor` | Replaced `<table>` block with card grid; moved `PagerNav` outside with centered alignment |
| `tests/ArggonStores.Web.Tests/Pages/OrdersPageTest.cs` | Updated test selector from `tbody tr` to `[data-testid^='order-card-']` |
> imported from issue #455

### 2026-09-19 @Arggon
Code review PR #456 — veredicto: APPROVE con cambios menores antes del merge.

Evidencia: revision estatica completa + OrdersPageTest 8/8 local + CI verde (ci + e2e) + smoke Playwright real-browser (ADR 0008): PASS 21/21 checks; screenshots y observaciones en /tmp/smoke-456/ del reviewer (01-11*.png, observations.json: 22 records, 0 fail; data seed ampliada a 66 pedidos via API storefront para ejercitar el pager de 7 paginas).

Verificado en navegador real (390/768/1280):
- Grid responsive 1/2/3 columnas segun breakpoint; sin scroll horizontal en 390px (scrollWidth == innerWidth).
- Click en card abre modal Detalles del Pedido (token coincide con API); cierre OK.
- Botones de accion con stopPropagation correcto: Marcar como Pagado / Completar cambian el badge sin abrir el modal.
- PagerNav centrado bajo el grid (delta 0.0px) y pagina 2 correcta.
- Filtro por estado funciona. data-testid order-card-{id}: mejora sobre los hermanos (CashShifts/SalesHistory no tienen testids en sus cards moviles).

Cambio pedido antes del merge:
1. InventoryCategoryModal.razor (flex gap-2 -> grid gap-2, commit 883ed0cb) — fuera del alcance de este item (no esta en el issue #455 ni en la descripcion del PR). Efecto medido en smoke: input y boton Agregar ahora se apilan a ancho completo (100%/100%, duplica la altura del bloque) y el flex-1 del input quedo muerto. Se pide: (a) revert y follow-up propio, o (b) justificar la intencion mobile-first en la descripcion del PR + eliminar el flex-1 residual. Si se busaba 50/50 lado a lado, falta grid-cols-2.

Notas no bloqueantes:
2. Orders.razor:12 usa lg:p-6; las 4 paginas hermanas del manager usan p-2 lg:p-6. Hoy lo tapa el p-2 lg:p-8 del main del ManagerLayout (8px de aire en mobile, smoke PASS) — por paridad conviene alinear a p-2 lg:p-6.
3. El reemplazo total de la tabla (tambien desktop) difiere del patron dual (tabla desktop + cards mobile) de los merges del 13-14/09, pero esta sancionado explicitamente por el issue #455 (Desktop: 3-column grid); queda como decision de producto documentada. Menor densidad de escaneo en desktop; si molesta en uso, filear follow-up.

Proceso: el trabajo se hizo sin item en tasks/ — regularizado por el reviewer (import de task-issue-455 con issue-roundtrip + claim a SebaRomeroX). La proxima: importar/crear el item antes de abrir el PR.
