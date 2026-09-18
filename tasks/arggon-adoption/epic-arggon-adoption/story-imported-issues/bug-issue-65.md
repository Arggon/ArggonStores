---
type: bug
status: in_progress
id: bug-issue-65
title: "issue #65: Storefront: doble carga inicial de productos al limpiar la URL del retorno de pago con ?page"
assignee: Arggon
parent: story-imported-issues
labels: [bug, blazor, priority-low]
created: "2026-09-16"
updated: "2026-09-18"
claimed_at: "2026-09-18T03:30:56.249Z"
issue: 65
---
### Problema
Detectado en el code review del PR #332 (#276). Tras procesar un retorno de pago con `?page=N` en la URL, la navegación de limpieza (`NavigateTo(cleanUrl, replace: true)`) dispara `LocationChanged` → `HandleLocationChanged` → `LoadProducts` **antes** del `LoadProducts()` explícito de la inicialización, generando dos fetchs consecutivos del catálogo (sin impacto de corrección, pero trabajo duplicado y posible flash de la grilla).

### Propuesta
Evitar la recarga duplicada: por ejemplo, ejecutar la limpieza de URL después de la carga inicial, o hacer que `HandleLocationChanged` no recargue cuando solo cambiaron params de limpieza (path idéntico).

### Verificación
bUnit: retorno con `?orderId=X&paymentStatus=Y&page=2` dispara exactamente una carga de productos de página 2.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #65

### 2026-09-18 @Arggon
Resuelto PRE-migración (commits 5baa937 + 9247dee) y re-verificado en auditoría 2026-09-18 (HEAD 6880a898): el retorno de pago se procesa en OnParametersSetAsync (después de leer ?page) y HandleLocationChanged descarta same-page, así la limpieza de URL ya no genera segunda carga (StorefrontPaymentReturnTest fija 'exactly once'). Issue GH #334 cerrado.
