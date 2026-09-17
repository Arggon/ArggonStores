---
type: task
status: in_progress
id: task-pos-surface-silent-failures-to-cashier
title: "POS: surface silent failures to cashier"
assignee: Arggon
branch: feat/task-pos-surface-silent-failures-to-cashier
parent: story-arggon-adoption
labels: [ux]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T00:19:09.627Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-pos-surface-silent-failures-to-cashier
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-pos-surface-silent-failures-to-cashier.md
  Leaves live only under a story. id is the filename stem: task-pos-surface-silent-failures-to-cashier.
  CLI `arggon create task pos-surface-silent-failures-to-cashier` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# POS: surface silent failures to cashier

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] `PendingOrdersSidebar` fallo de update de estado de orden (`ExecuteAction` catch, antes solo log): banner de error visible en el sidebar "No se pudo actualizar el pedido — reintente" (role=alert, descartable), lista sin cambios. `PendingOrdersSidebar.razor(.cs)`
- [x] `PendingOrdersSidebar` recibo: fallo de fetch (`PrintReceipt` catch, antes solo log) muestra "No se pudo cargar el recibo del pedido"; venta inexistente (antes no-op silencioso) muestra "No se encontró el recibo del pedido". Camino feliz sin cambios.
- [x] `PendingOrdersSidebar` refresh inicial fallido: ya contaba con banner "Error al cargar" (`loadError`); verificado, sin cambios necesarios.
- [x] Escáner: scans solapados descartados por `_isProcessingScan` (`Checkout.OnBarcodeScanned`, antes retorno silencioso) ahora muestran aviso neutral no-error "Escaneo omitido: se está procesando el escaneo anterior" (Toast estilo info vía `ShowInfoStatus`); sigue sin encolarse (un scan aceptado = una mutación de carrito). `Checkout.razor(.cs)`
- [x] Specs actualizadas al nuevo comportamiento: `docs/specs/spec-pos-pending-orders-polling-077.md` (Order status update fails) y `docs/specs/spec-barcode-scanning-010.md` (Overlapping scans).
- [x] Tests bUnit: banner en fallo de update, banner en fallo/falta de recibo, camino feliz de recibo sin banner, aviso de scan solapado con una sola lookup y una sola mutación de carrito. `dotnet build` root OK; `tests/ArggonStores.Web.Tests` 933/933 verde.

## Notes

### 2026-09-16 @Arggon
Origen: ola W07 (task-refactor-specs-w07-pos-core, PR #95). Dos fallas silenciosas verificadas: (1) `PendingOrdersSidebar`: fallos de update de estado de órdenes y del refresh inicial son solo log, sin superficie visible para el cajero; (2) escáner de códigos: scans solapados se descartan silenciosamente (`_isProcessingScan`) sin feedback. `spec-pos-pending-orders-polling-077` y `spec-barcode-scanning-010` documentan el comportamiento real. Añadir feedback (toast/banner) o documentar como decisión de producto.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #134: 3 sitios silenciosos corregidos (fallos de actualización de pedido y de recibo → banners dismissibles con role=alert; venta faltante → banner específico) + escaneo superpuesto → notice neutral informativo sin cambiar lógica. Specs 077/010 actualizadas donde codificaban el comportamiento silencioso. Los otros errores de Checkout ya usaban ShowStatus (verificado). 5 tests bUnit; 933/933. Follow-ups archivados: unificación ToastType (enum sin Error) y decisión documentada del hub polling.
