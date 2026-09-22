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

### 2026-09-22 @Arggon
Code review PR #456 (re-review de 9ac94ca5, layout dual tabla/cards) — **veredicto: APPROVE, sin cambios bloqueantes**. 1 recomendación (tabla desktop en lg–xl) + notas; queda a criterio del coordinador arreglarla ahora o filear follow-up.

**Evidencia**
- Estática: diff completo `origin/dev...9ac94ca5` (3 archivos, +111/-33) contra `spec-mobile-card-list-pattern-139` y los hermanos `SalesHistory`/`CashShifts`.
- Gates locales (nota 5: `ci.yml` no dispara en PRs a `dev`): `dotnet build` 0 errores; `dotnet format --verify-no-changes` OK; `OrdersPageTest` 8/8; **Web.Tests 1384/1384**; **Api.Tests 1088/1088**. La primera corrida completa de Web.Tests quedó colgada en el testhost (>14 min idle) y el rerun con `--blame-hang` marcó 1 flake de timing en `AccountPagesTest.Orders_HardLoad_SessionRestoresLate` (preexistente, #260; pasó 3/3 aislado y la corrida limpia final dio 1384/1384).
- Smoke real-browser ADR 0008 (Playwright CLI/chromium sobre stack Aspire real, API :5000 + Blazor :8080, 80 pedidos con pager de 8 páginas): **42/44 checks PASS, 0 errores de consola** en 1280/1024/768/390 px. Evidencia en `/tmp/arggon/smoke-456/`: `r2-*.png` + `r2-observations.json`.

**Verificado en navegador real**
- Layout dual correcto por breakpoint (tabla ≥1024 / cards <1024, medido con `offsetParent` en los 4 anchos); sin scroll horizontal de página en ninguno.
- Primera fila/card == API page 1 (nombre + token); pager por breakpoint visible y funcional (Siguiente/Anterior, "página 2 de 8").
- Click en fila/card abre "Detalles del Pedido" y cierra OK.
- "Marcar como Pagado": no abre modal (stopPropagation), la fila/card pasa a Pagada + Completar y la API confirma `status=Paid` (persistencia) — verificado a 1280 y 390.
- Filtro "Pagada": 10/10 filas Pagada; vuelta a Todos OK.
- Cards mobile: gap medido 12px (el mix `block lg:hidden flex ...` resuelve a flex, sin regresión de gap).
- InventoryCategoryModal: input/botón apilados y dentro del modal a 390 (310px) y 1280 (400px); `flex-1` residual eliminado en 9ac94ca5 + justificación en la descripción del PR → opción (b) de la review anterior cumplida.

**Recomendación (no bloqueante): tabla desktop en lg–xl**
La tabla necesita 994px; el contenedor tiene 672px @1024 y 928px @1280 → scroll horizontal interno de 322px/66px: a 1024 quedan Fecha y Acciones fuera de pantalla y a 1280 "Cancelar" queda clipeado ("Marcar como Pagado" wrappea a 3 líneas). `CashShifts` tiene el mismo patrón (1016px; 346/90px @1024/1280) y `SalesHistory` entra a 1280 (699–928px), por eso no lo bloqueo; pero es accionable y acotado: compactar celdas (`px-3`, `whitespace-nowrap`, labels cortos), ocultar Pedido/Fecha debajo de `xl` (`hidden xl:table-cell`) o truncar el token. Capturas: `r2-1024-orders.png`, `r2-1280-orders.png`.

**Notas no bloqueantes**
1. `Orders.razor:12` usa `lg:p-6`; las hermanas usan `p-2 lg:p-6` (a 390px: h1 x=8px en Orders vs 16px en Inventory). Paridad pendiente de la review anterior (era nota).
2. Tests: `OrdersPageTest.cs:89` ahora clickea la card mobile — se perdió la única cobertura del click en fila desktop; el pager mobile no tiene test de presencia/paginado; el comentario de `OrdersPageTest.cs:98` ("Single pager under the orders table") quedó stale (ahora son dos).
3. Docs: `spec-mobile-card-list-pattern-139` enumera consumidores (cash, sales history, dashboard) — Orders ahora consume el patrón: sumarlo (mismo PR o follow-up). Su sinopsis "pagination footer sits outside both layouts" no coincide con el patrón real por breakpoint (SalesHistory/CashShifts/Orders): drift preexistente, follow-up sugerido.
4. a11y preexistente (no de este PR): cards/filas clickeables sin `role`/`tabindex`, igual que SalesHistory.
5. Proceso/CI: `ci.yml` solo dispara en PRs a `master`; este PR va a `dev` → esta revisión no tuvo checks (tampoco #479/#480). Gates replicados localmente; sugiero item para habilitar CI en PRs a dev.

**A favor**: el layout sigue el patrón dual de SalesHistory casi verbatim (mismos `orders-pagination-desktop/mobile`, stopPropagation, clases de card) — consistencia con los merges del 13-14/09 y resuelve la nota #3 anterior; `data-testid="order-card-{id}"` mejora sobre CashShifts/SalesHistory (que no tienen testid en cards mobile); sin errores de consola ni scroll horizontal de página.
