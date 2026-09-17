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

### Acceptance
- [x] 429 con `Retry-After` en el path de sync (upsert y delete de carrito vacío): mensaje claro a nivel de carrito ("Demasiadas solicitudes. Vuelve a intentarlo en N segundos.", código `cart-rate-limited`) y ventana de backoff armada (`_rateLimitedUntil`, reloj inyectable `TimeProvider`).
- [x] Mientras la ventana está abierta, TODA sincronización (upsert, retry del delete pendiente, re-create por 404) se suprime: cero requests contra la fixed window de `CartPolicy`; las mutaciones quedan locales y el error persiste hasta que un sync post-ventana tenga éxito.
- [x] 429 SIN `Retry-After` (o con header no parseable) y demás errores: siguen en sus paths genéricos existentes, sin backoff (verificado por test).
- [x] Tests con `FakeTimeProvider`: mensaje mostrado; sin retry antes de la ventana; retry permitido después; caso sin header. Suite `ArggonStores.Web.Tests` 945/945 verde (x2 runs).
- [x] `dotnet build` raíz sin errores.

- #310 (rate limiting storefront products)

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #45

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #141: ventana _rateLimitedUntil con TimeProvider inyectable; gate al inicio de sync cubre upsert, delete pendiente y 404-recreate manteniendo persistencia local durante la ventana; Retry-After parsea enteros y HTTP-date; 429 sin header útil mantiene path genérico; error a nivel carrito (correcto: CartPolicy es ventana fija per-IP). 3 tests con FakeTimeProvider (boundary de ventana, delete post-ventana, sin header). 945/945. Hallazgo archivado: el retry del conflicto 409 no intercepta 429 dentro de ResolveConflictWithServerAsync (el gate contiene los syncs siguientes).
