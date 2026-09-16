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

### Acceptance
- [x] Token removal at consumption point: `Storefront.OnParametersSetAsync` payment-return lookup removes `order_token_{orderId}` via `localStorage.removeItem` once the fetched order's `PaymentStatus` is terminal (Paid/Failed/Refunded/Cancelled, or return-param "success").
- [x] Non-terminal statuses (Pending/Authorized) keep the token — the post-payment return of the same order still needs it for the status lookup (payment-return flow not broken).
- [x] "Pagar Ahora" retries unaffected: they use the in-memory `orderConfirmation.OrderToken`, not localStorage.
- [x] Sweep option evaluated and declined: enumerating arbitrary localStorage keys requires new JS interop surface + token timestamps (breaking format change); removal-at-consumption alone covers the consumed-token lifecycle per item guidance.
- [x] bUnit tests (StorefrontPaymentReturnTest): terminal status → removeItem invoked with exact key, unrelated keys untouched; pending/authorized → no removeItem; Failed/Refunded/Cancelled → removeItem. 10/10 in class, 910/910 suite green (`dotnet test tests/ArggonStores.Web.Tests`).


### 2026-09-16 @Arggon
Review verdict (coordinator): APPROVED. PR #123: remoción en el punto de consumo real — tras lookup de estado con PaymentStatus terminal (Paid/Failed/Refunded/Cancelled + spelling de URL), conservando el token para Pending/Authorized cuyo retorno de MP aún lo necesita (por eso NO en confirmación/ClearCartAfterOrder). 4 tests bUnit del ciclo. 910/910. Follow-up archivado: sweep de tokens abandonados (formato envelope {token, createdAt}).
