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

## Acceptance

- [x] `RateLimiting/RateLimiterPolicyExtensions.cs` — `AddAppRateLimiting(IServiceCollection)` con todas las políticas (Login, Register, PaymentPreference, Cart, Order, StorefrontPaymentPreference, Antiforgery, PublicRead, AuthenticatedApi), OnRejected (429 + Retry-After + body español) y helpers de partición fixed/sliding con lectura de config deduplicada (`ReadRateLimitConfig`).
- [x] `RateLimiting/NonOwningRateLimiter.cs` y `RateLimiting/NonOwningChainedRateLimiter.cs` — wrappers non-owning extraídos de `Program`.
- [x] `RateLimiting/OrderTokenPartitionValidator.cs` — `IOrderTokenPartitionValidator` inyectable (singleton, con `IMemoryCache`) + `StorefrontPaymentPreferenceLimiterStore` singleton en DI que reemplaza los 3 diccionarios estáticos.
- [x] `ForwardedHeaders/ForwardedHeadersExtensions.cs` — `UseAppForwardedHeaders(this WebApplication)` con KnownProxies/KnownNetworks CIDR, sin cambios de comportamiento.
- [x] `Program.cs` reduce ~320 líneas de infraestructura a `AddAppRateLimiting()` + `app.UseAppForwardedHeaders()`; nombres de política, ventanas/límites, keying, sección de config, RejectionStatusCode y Retry-After byte-idénticos.
- [x] Tests: helper compartido `RateLimitAssertions.AssertTooManyRequestsAsync` (Common) deduplica el bloque 429+Retry-After+body en Order/PublicRead/Cart/PaymentPreference rate-limit tests; suites de rate limiting intactas en comportamiento.
- [x] `dotnet build` root OK; `dotnet test tests/ArggonStores.Api.Tests` 1022/1022 green; `dotnet test tests/ArggonStores.Web.Tests` 965/965 green; `arggon validate` ok.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #147: extracción pura — AddAppRateLimiting + clases dedicadas (NonOwning*RateLimiter, OrderTokenPartitionValidator con IMemoryCache, limiter stores) + UseAppForwardedHeaders; Program.cs 1090→590 líneas; nombres de política byte-idénticos (literales, constants es ítem aparte); paridad de comportamiento probada por las suites de rate-limit existentes sin cambios (1022/1022 Api.Tests). Bonus DRY del body: AssertTooManyRequestsAsync aplicado a las 4 suites con bloque duplicado.
