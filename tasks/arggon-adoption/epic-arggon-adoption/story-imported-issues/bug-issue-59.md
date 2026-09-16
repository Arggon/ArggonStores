---
type: bug
status: in_progress
id: bug-issue-59
title: "issue #59: MyOrders: página queda en 'Cargando pedidos...' al navegar directo por race de restauración de sesión"
assignee: Arggon
branch: fix/bug-issue-59
parent: story-imported-issues
labels: [bug, blazor]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T20:54:46.591Z"
issue: 59
worktree_path: /home/arggon/Projects/ArggonStores-am-bug-issue-59
---
### Problema
Detectado en el smoke manual de #278. Al cargar `/account/orders` directamente (full page load), la página llama `AccountClient.GetOrdersAsync` en `OnInitializedAsync` solo si `CustomerSession.IsAuthenticated`, pero la restauración de sesión (`POST /api/account/refresh` → `/api/account/me`) completa después de la inicialización. Resultado: la página queda pegada en "Cargando pedidos..." para siempre (no se hace ninguna request de órdenes, sin error visible). Funciona si se llega por navegación SPA con sesión ya restaurada.

### Solución propuesta
- Hacer que el estado de sesión señale readiness (p. ej. esperar la restauración o suscribirse a un cambio de estado de `CustomerSession`) antes del gate de carga en `MyOrders.razor`.

### Verificación
- bUnit reproduciendo el race + smoke manual con page.goto directo a /account/orders.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #59
