---
type: task
status: in_progress
id: task-issue-64
title: "issue #64: Higiene de tokens de pedido en localStorage (order_token_*) nunca se eliminan"
assignee: Arggon
branch: feat/task-issue-64
parent: story-imported-issues
labels: [blazor, priority-low, reliability]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T23:41:17.371Z"
issue: 64
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-64
---
### Problema
Detectado en el code review de seguridad del PR #332. Los tokens de consulta de estado de pedido (`order_token_{orderId}` en localStorage, usados por el checkout anónimo) nunca se eliminan tras la confirmación/consulta, acumulando credenciales válidas de pedidos en el navegador del cliente.

### Propuesta
Eliminar la entrada de localStorage cuando el pedido alcanza estado terminal (pagado/cancelado) o tras la confirmación mostrada al usuario, según el diseño del checkout anónimo.

### Verificación
Test/Playwright: tras confirmación, `localStorage` ya no contiene `order_token_{id}` del pedido confirmado.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #64
