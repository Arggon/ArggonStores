---
type: task
status: in_progress
id: task-issue-60
title: "issue #60: POS: migrar estados de PendingOrdersSidebar al helper OrderStatusDisplay (ternario lossy + render crudo)"
assignee: Arggon
branch: feat/task-issue-60
parent: story-imported-issues
labels: [enhancement, blazor]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T08:20:41.530Z"
issue: 60
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-60
---
### Problema
Follow-up de #278 (code review de calidad). `PendingOrdersSidebar.razor:54` usa un ternario binario `PaymentStatus == "Pending" ? "Pendiente" : "Pagado"` que mapea `Authorized`, `Failed`, `Refunded` y `Cancelled` todos a "Pagado" (lossy), y la línea 139 renderiza `@detailOrder.PaymentStatus` crudo. Además `Orders.razor:20-24` (filtro dropdown) usa wording distinto al canónico del helper ("Pendiente de Pago"/"Pagado"/"Completado"/"Cancelado").

### Solución propuesta
- Migrar todos los renders de estado de `PendingOrdersSidebar.razor` al helper `Helpers/OrderStatusDisplay` (creado en #278).
- Alinear el wording del dropdown de filtro de `Orders.razor` con las labels canónicas del helper (los `value` del filtro quedan como enum crudo).
- Opcional: `GetStatusClass` en `Orders.razor` sigue keyeando al string crudo; evaluar consolidar.
- Evaluar `FrozenDictionary` en `OrderStatusDisplay` si las listas crecen (sugerencia del review).

### Verificación
- bUnit + smoke manual del sidebar POS.

### Acceptance
- [x] `PendingOrdersSidebar.razor` badge label (ex ternario lossy) usa `OrderStatusDisplay.GetPaymentStatusLabel` — Authorized/Failed/Refunded/Cancelled ya no caen en "Pagado".
- [x] Detalle modal (ex render crudo de `PaymentStatus`) usa `GetPaymentStatusLabel` + nuevo `GetPaymentStatusBadgeClass`.
- [x] `GetStatusBadgeClass` eliminado del code-behind del sidebar; badge classes centralizadas en el helper.
- [x] Dropdown de filtro de `Orders.razor` alineado a labels canónicas del helper (values siguen como enum crudo).
- [x] Tests: teoría por estado en `PendingOrdersSidebarTest` (6 estados → label canónica) + teoría de badge class en `OrderStatusDisplayTest`; suite Web.Tests completa en verde.
- [x] `dotnet build` raíz sin errores; `arggon validate` verde antes del commit.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #60

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #168: el ternario perdio 4 estados (Authorized/Failed/Refunded/Cancelled mostraban Pagado) y el modal renderizaba el enum crudo; ahora sidebar usa GetPaymentStatusLabel (ya tenia las 6 variantes), nuevo GetPaymentStatusBadgeClass con fallback neutro para desconocidos, Orders.razor canonicaliza labels del filtro (value sigue siendo enum per body). Theory de 6 estados + theory de badges. 1031/1031. Follow-up menor anotado: GetStatusClass de Orders.razor aun por strings (requiere variante de badge para order-status).
