---
type: bug
status: in_progress
id: bug-issue-66
title: "issue #66: Storefront: URL sucia y título engañoso cuando llega solo orderId sin paymentStatus"
assignee: Arggon
branch: fix/bug-issue-66
parent: story-imported-issues
labels: [bug, blazor, priority-low]
created: "2026-09-16"
updated: "2026-09-18"
claimed_at: "2026-09-18T03:48:39.922Z"
issue: 66
worktree_path: /home/arggon/Projects/ArggonStores-bug-issue-66
---
### Problema
Detectado en el code review del PR #332 (#276). En `Storefront.razor.cs`, el flujo de retorno de pago solo se procesa (y la URL se limpia) cuando están **ambos** params (`orderId` y `paymentStatus`). Si la URL llega solo con `?orderId=X`:
- El campo `paymentReturnOrderId` se setea → se renderiza la vista de confirmación, pero titulada "Pedido Creado" (`ReturningFromPayment=false`), lo que puede confundir.
- La URL queda con el param sin limpiar.

### Propuesta
Definir comportamiento explícito para `orderId` sin `paymentStatus`: o tratarlo como retorno incompleto (mostrar confirmación normal y limpiar la URL), o ignorar el param huérfano por completo sin setear estado.

### Verificación
bUnit: `?orderId=X` sin `paymentStatus` produce el estado y URL definidos en el diseño.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #66
