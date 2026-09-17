---
type: task
status: in_progress
id: task-issue-6
title: "issue #6: API: constantes para nombres de políticas de rate limiting y perfiles de caché + comentario stale de evicción de particiones"
assignee: Arggon
branch: feat/task-issue-6
parent: story-imported-issues
labels: [priority-low, refactor, api]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T07:46:59.434Z"
issue: 6
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-6
---
Follow-up del review de calidad de #305 (PR #421).

## Problema

Los nombres de política/perfil viven como literales dispersos y un typo solo falla en runtime (primera request):

- `"PublicReadPolicy"` ×7 (Program.cs + Storefront/Public/Marketplace controllers)
- `"PublicRead"` output-cache ×4 y perfil de caché ×4

Además el comentario en `Program.cs` (~759-766, política `StorefrontPaymentPreferencePolicy`) afirma que "the middleware's partition cache never evicts" — verificado contra la fuente de .NET 10: `DefaultPartitionedRateLimiter` hace heartbeat y evicta particiones idle >10s. El comentario justifica los diccionarios estáticos con un hecho falso; siguen siendo belt-and-braces, pero el motivo documentado está desactualizado.

## Propuesta

- [x] `internal static class RateLimitPolicies` / `CachePolicies` (o similar) con las constantes, usadas en atributos y registros
- [x] Actualizar el comentario de evicción con la semántica real de .NET 10 (idle >10s, no-owning wrappers)
- [x] Relacionado: #375 (extraer infra de rate limiting de Program.cs) — las constantes encajan ahí naturalmente

## Acceptance

- [x] `RateLimitPolicies` (9 constantes + `Default`) y `CachePolicies.PublicRead` definidos en `src/api/ArggonStores.Api/RateLimiting/RateLimitPolicies.cs`; únicos sitios con los literales.
- [x] Los 9 nombres de política reemplazados en la registro (`RateLimiterPolicyExtensions.AddAppRateLimiting`) y en los 7 controllers (Account, Auth, Public, Marketplace, Sales, Stores, Storefront) — 35+ sitios; grep prueba que no quedan literales fuera de la clase de constantes.
- [x] Perfil `ResponseCache` + política `OutputCache` `"PublicRead"` usan `CachePolicies.PublicRead` (Program.cs + StorefrontController + PublicController).
- [x] Comentario stale de evicción corregido en `RateLimiterPolicyExtensions.cs` (`DefaultPartitionedRateLimiter` hace heartbeat y evicta particiones idle >10s en .NET 10; los wrappers no-owning siguen siendo necesarios para no disponer limiters compartidos).
- [x] Refactor puro: `dotnet build` raíz 0 errores; suite `ArggonStores.Api.Tests` 1049/1049 verde sin cambios en tests (dos corridas previas tuvieron 1 fallo timing-flaky en tests de window-reset que pasan en re-run).

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #6

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #165: RateLimitPolicies + CachePolicies con ~45 literales reemplazados (registro + 7 controllers + pares OutputCache/ResponseCache), comentario stale de eviccion corregido con el comportamiento real de .NET 10 (heartbeat + eviccion >10s de particiones idle, wrappers non-owning requeridos para no disponer limiters compartidos); paridad por suites sin cambios (1049/1049). Falke observado: Login_RateLimit_WindowResetsAfterExpiry 2/4 corridas - ya trackeado en task-issue-26.
