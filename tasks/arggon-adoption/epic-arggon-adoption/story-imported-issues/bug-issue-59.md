---
type: bug
status: done
id: bug-issue-59
title: "issue #59: MyOrders: página queda en 'Cargando pedidos...' al navegar directo por race de restauración de sesión"
assignee: Arggon
branch: fix/bug-issue-59
parent: story-imported-issues
labels: [bug, blazor]
created: "2026-09-16"
updated: "2026-09-16"
issue: 59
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

### Acceptance
- [x] bUnit `Orders_DirectPageLoad_SessionRestoresAfterRender_LoadsOrdersOnce` reproduce el race (falla en rojo antes del fix: la página nunca carga pedidos) y pasa tras el fix: `GetOrdersAsync` se llama exactamente una vez cuando la sesión se restaura después del render inicial.
- [x] SPA navigation no doble-carga: `Orders_SessionChange_AfterFirstLoad_DoesNotReload` verifica una sola request ante notificaciones posteriores de sesión.
- [x] `MyOrders.razor` se suscribe a `CustomerSession.OnChange` (patrón `OnChange += handler` / `Dispose` con `-=` igual que `CheckoutPanel.razor`) y carga la primera página cuando `IsAuthenticated` pasa a true, con guardia `hasLoadedFirstPage`.
- [x] `CustomerAuthGate.razor` re-renderiza en `OnChange` (con unsubscribe en Dispose) para que una sesión restaurada después del render revele el contenido sin recargar manualmente.
- [x] `dotnet build` (root slnx) sin errores; `dotnet test tests/ArggonStores.Web.Tests` 845/845 verde.

### 2026-09-16 @Arggon
Review verdict (coordinator): APPROVED. PR #110: suscripción reactiva a CustomerSession.OnChange (patrón CheckoutPanel, unsubscribe en Dispose), guardia hasLoadedFirstPage evita doble carga en SPA, y CustomerAuthGate re-renderiza para revelar contenido cuando la sesión se restaura tarde. Test rojo→verde del race. 845/845. Follow-up archivado: aplicar el mismo patrón a MyProfile.

### 2026-09-16 @Arggon
Smoke E2E post-merge (delegado, FAIL — regresión/gap residual): hard page load en /account/orders reproduce 4/4 el stuck en 'Cargando pedidos...' (>20s) aunque TODA la secuencia de red completa (antiforgery 200 → refresh 200 → /me 200 → orders 200). El fix de PR #110 está presente (suscripción + guardia) pero el componente no re-renderiza tras la carga post-restauración en el path de hard-load; la app sigue interactiva y sin errores de consola. Hipótesis: el test bUnit cubrió MyOrders aislado, no compuesto dentro de CustomerAuthGate. Evidencia: /tmp/smoke-s2-4-hardload-5s.png, -8-reload.png, -5-retest.png. Se archiva bug de seguimiento.
