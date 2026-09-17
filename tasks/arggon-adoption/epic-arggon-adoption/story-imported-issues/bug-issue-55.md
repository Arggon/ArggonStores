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
