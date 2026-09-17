---
type: task
status: in_progress
id: task-issue-45
title: "issue #45: Storefront cart sync: honrar Retry-After del CartPolicy en errores 429"
assignee: Arggon
branch: feat/task-issue-45
parent: story-imported-issues
labels: [enhancement]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T00:48:21.707Z"
issue: 45
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-45
---
### Problema
`ApiClient` ya extrae `Retry-After` en `ApiException.RetryAfter` (ApiClient.cs ~:180), pero el path de sync del carrito (`StorefrontCartState.SyncCartWithServerCoreWithIntentResetAsync` y related) no lo honra: los errores 429 se capturan y se degradan a error de línea/carrito sin reintentar ni paced-retry. Hoy no hay loop de retry, así que no hay martilleo, pero si en el futuro se agrega cualquier reintento automático (p.ej. al reconectar o al reintentar sync pendiente), se debe respetar `Retry-After` para no convertir 1 request en N contra el fixed window de `CartPolicy` (60 req/15 min).

### Propuesta
Cuando se introduzca lógica de reintento de sync de carrito, respetar `ApiException.RetryAfter` (backoff) y documentar el comportamiento ante 429 (degradación actual vs reintento diferido).

### Refs
- Code review de seguridad del PR de #286 (INFO, no bloqueante)
- #310 (rate limiting storefront products)

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #45
