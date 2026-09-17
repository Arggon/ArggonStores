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

- [ ] `internal static class RateLimitPolicies` / `CachePolicies` (o similar) con las constantes, usadas en atributos y registros
- [ ] Actualizar el comentario de evicción con la semántica real de .NET 10 (idle >10s, no-owning wrappers)
- [ ] Relacionado: #375 (extraer infra de rate limiting de Program.cs) — las constantes encajan ahí naturalmente

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #6
