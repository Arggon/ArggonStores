---
type: task
status: in_progress
id: task-issue-38
title: "issue #38: API: extraer infraestructura de rate limiting de Program.cs a clases dedicadas (SRP)"
assignee: Arggon
branch: feat/task-issue-38
parent: story-imported-issues
labels: []
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T02:00:42.964Z"
issue: 38
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-38
---
Follow-up de refactor del code review de calidad de #288.

`Program.cs` acumuló ~320 líneas de infraestructura de rate limiting (particiones fixed/sliding, chained limiter non-owning, validación de order token, Forwarded Headers) en el composition root. Extraer a:

- `RateLimiting/RateLimiterPolicyExtensions.cs` (extensiones de `RateLimiterOptions`/`IServiceCollection`)
- `RateLimiting/NonOwningChainedRateLimiter.cs` y `NonOwningRateLimiter.cs`
- `RateLimiting/OrderTokenPartitionValidator.cs` (inyectable, con `IMemoryCache`)
- `ForwardedHeaders/ForwardedHeadersExtensions.cs`

También mover los diccionarios estáticos a un servicio singleton en DI (mejora testabilidad; hoy los tests esquivan el estado compartido con tokens/IPs únicos por test). DRY: deduplicar la lectura de config `PermitLimit/Window` repetida en los 3 helpers, y extraer helper compartido `RateLimitAssertions.AssertTooManyRequestsAsync` (bloque 429+Retry-After+body duplicado en 3 archivos de test).

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #38
