---
type: task
status: in_progress
id: task-issue-37
title: "issue #37: API: agregar índice en EcommerceOrders.OrderToken (doble seq scan por request de payment-preference)"
assignee: Arggon
branch: feat/task-issue-37
parent: story-imported-issues
labels: [security]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T20:25:56.631Z"
issue: 37
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-37
---
Descubierto en el code review de seguridad de #288.

`POST /api/storefront/orders/{id}/payment-preference` resuelve la orden por `OrderToken` y, desde el rate limiting por token, la partition function también valida el token contra BD (`EcommerceOrders.Any(o => o.OrderToken == token)`). `OrderToken` no tiene índice (`PosDbContext` solo indexa `StoreId`), así que cada request con token no-cacheado hace un **seq scan**, y el flujo completo puede hacer **dos scans** por request (policy + endpoint).

Mitigación: migración EF con `HasIndex(o => o.OrderToken)` (único o no único, según reglas de negocio). La partición IP (30/15min) acota el abuso, pero el índice es la corrección adecuada para el endpoint preexistente también.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #37
