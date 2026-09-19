---
type: task
status: todo
id: task-per-store-delivery-and-paynow-gating
title: Per-store delivery toggle (admin panel) + storefront gating of pay-now when MercadoPago is disabled (reqs 1+2)
parent: commerce-capabilities-per-store-unified-auth-ux
labels: [ecommerce, api, blazor]
created: "2026-09-19"
updated: "2026-09-19"
---


<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/commerce-capabilities-per-store-unified-auth-ux/task-per-store-delivery-and-paynow-gating.md
  Leaves live only under a story. id is the filename stem: task-per-store-delivery-and-paynow-gating.
  CLI `arggon create task per-store-delivery-and-paynow-gating` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Per-store delivery toggle (admin panel) + storefront gating of pay-now when MercadoPago is disabled (reqs 1+2)

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-19 @Arggon
Requisitos originales del producto (2026-09-19): (R1) 'Necesitamos agregar una opcion para que cada tienda desde su panel de administracion puedan activar o desactivar las ventas con delivery. Similar a como ya se hace con las ventas por mercadopago.' (R2) 'si el pago por mercadopago esta deshabilitado en una tienda, las ventas por del ecommerce/storefront no deberia mostrar la opcion de pagar ahora.'

### 2026-09-19 @Arggon
Review verdict (coordinator): APPROVED con verificación independiente completa. PR #478 — patrón MP replicado fielmente (StoreSettings 1:1 + migración default true no destructiva); fail-open en payload público vs fail-closed en API (distinción correcta); GetAsync read-only para paths públicos (GetOrEnsure escribe — buen catch); mapper con el mismo criterio del resolver. VERIFICACIÓN PROPIA (browser + API): R2 end-to-end — confirmación de orden SIN 'Pagar Ahora' con MP off; R1 — switch 'Ventas con delivery' en panel, toggle off persistido (payload público), checkout resultante sin opción de entrega NI campos de envío (re-check determinístico limpio), pickup forzado; API delivery-off rechaza órdenes Delivery (integración del agente); estado restaurado. Suites 1419/1419 + 1104/1104. Mergeado en dev. Requisitos R1+R2 del producto cumplidos.
