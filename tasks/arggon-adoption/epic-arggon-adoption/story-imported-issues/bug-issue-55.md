---
type: bug
status: in_progress
id: bug-issue-55
title: "issue #55: StoreDetail: GetPublicStoreAsync sin CancellationToken (unificar con patrón del storefront)"
assignee: Arggon
branch: fix/bug-issue-55
parent: story-imported-issues
labels: [bug, blazor, refactor, performance]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T00:00:11.731Z"
issue: 55
worktree_path: /home/arggon/Projects/ArggonStores-am-bug-issue-55
---
### Problema
`StoreDetail.razor` (~línea 167) llama `GetPublicStoreAsync` sin `CancellationToken`, igual que hacía el storefront antes de #279. Es un await de red no cancelable: si el usuario navega fuera mientras la API está lenta, la continuación puede tocar estado tras el `Dispose()`.

### Solución propuesta
- Pasar un token ligado a la cancelación de disposal de la página y capturar `OperationCanceledException` por separado (sin loguearla), como se hizo en `Storefront.razor.cs:197` (PR #347).
- Evaluar si hay otras páginas con fetches de tienda sin token y unificar el patrón (posible helper de extensión).

Origen: follow-up de #279 (code review de calidad, nit).

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #55

### Aceptación
- [x] `StoreDetail.razor` pasa un token ligado a disposal (`disposeCts.Token`) a `GetPublicStoreAsync`; `OperationCanceledException` capturado por separado, sin loguearlo y sin tocar estado tras `Dispose()` (el `finally` se eliminó: la cancelación deja `isLoading`/`loadError` intactos).
- [x] Sweep de `GetPublicStoreAsync`: `IMarketplaceClientService` ya acepta `CancellationToken` (threading completo hasta `HttpClient`); el único sitio sin token era StoreDetail — unificado con el patrón de `Storefront.razor.cs`.
- [x] Helper de extensión NO extraído: solo quedan 2 sitios con el mismo plumbing (Storefront + StoreDetail); por debajo del umbral de 3+ y Storefront ya fija el precedente per-site.
- [x] Tests bUnit (`StoreDetailCancellationTest`): disposal mid-flight con TaskCompletionSource no escribe estado tras Dispose ni loguea la cancelación; happy path sin cambios.
- [x] `dotnet build` (root slnx) OK; `dotnet test tests/ArggonStores.Web.Tests` 921/921 green.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #128: patrón de Storefront portado (disposeCts + OCE capturado sin loguear) y mejora correcta: removió el finally isLoading=false que escribía estado post-Dispose. Solo 2 sitios con el plumbing → sin helper (bajo el umbral). Test bUnit con TCS: dispose mid-flight → sin escritura ni log. 921/921. Observación anotada en follow-up: CTS por-load si re-entrancia por parámetros llegara a importar.
