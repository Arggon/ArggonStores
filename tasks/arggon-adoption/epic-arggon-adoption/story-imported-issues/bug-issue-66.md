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

### Acceptance
Nota (2026-09-18): la mitad "título engañoso" del problema ya estaba resuelta de antemano — el guard de ambos params en `OnParametersSetAsync` evita setear `paymentReturnOrderId` cuando falta `paymentStatus`. Este ítem cierra la mitad "URL sucia" (param huérfano persistente).

- [x] `?orderId=X` sin `paymentStatus` NO setea estado de retorno de pago: sin banner de confirmación ("Estado del Pedido" / "Pedido Creado") y sin consulta de estado de orden.
- [x] El param huérfano se elimina de la URL con `NavigateTo(cleanUrl, replace: true)` (sin entrada de historial), reusando la forma existente de URL limpia; otros params (p. ej. `?page=2`) sobreviven.
- [x] La limpieza NO dispara recarga extra de productos: la navegación replace es same-page, el guard de `HandleLocationChanged` la omite → los productos cargan exactamente una vez.
- [x] El caso ambos-params (`orderId` + `paymentStatus`) conserva el retorno completo: estado "Estado del Pedido", una sola consulta de orden, URL limpiada (tests preexistentes verdes).
- [x] bUnit: `OrphanOrderIdWithoutPaymentStatus_StripsParam_NoPaymentReturnState_SingleLoad` y `OrphanOrderId_StripsParam_KeepingOtherParams_SingleLoad` + suite `ArggonStores.Web.Tests` completa verde (1324/1324).

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #66

### 2026-09-18 @Arggon
Fix implementado en fix/bug-issue-66. Contexto: la mitad 'titulo engañoso' del reporte ya estaba resuelta de antemano — el guard de ambos params (orderId + paymentStatus) en OnParametersSetAsync evita setear paymentReturnOrderId ante un orderId huerfano, por lo que nunca se renderizaba la confirmacion 'Pedido Creado'. Este fix cierra la mitad restante 'URL sucia': cuando llega orderId sin paymentStatus se hace strip del param con NavigateTo(cleanUrl, replace: true) reusando la forma existente de armar la URL limpia (parametro extraido a StripPaymentReturnParamsFromUrl), sin setear estado de pago y sin recarga extra de productos (la navegacion replace es same-page y el guard de HandleLocationChanged la omite; ?page=2 sobrevive). Evidencia: bUnit OrphanOrderIdWithoutPaymentStatus_StripsParam_NoPaymentReturnState_SingleLoad y OrphanOrderId_StripsParam_KeepingOtherParams_SingleLoad (sin banner de retorno, URI sin orderId, GetStorefrontProductsAsync Times.Once, GetOrderStatusAsync Times.Never); tests de ambos-params verdes; suite Web completa 1324/1324.

### 2026-09-18 @Arggon
Review verdict (coordinator): APPROVED. PR #436 — reestructuración correcta de OnParametersSetAsync (early-return sin params / rama huérfana strip-sin-estado / guard once-per-return intacto / StripPaymentReturnParamsFromUrl compartido); tests cubren estado+URL+carga única (Times.Once) y fortalecen el caso ambos-params; suite 1324/1324. Mergeado en dev. Issue GH #333 cerrado.
