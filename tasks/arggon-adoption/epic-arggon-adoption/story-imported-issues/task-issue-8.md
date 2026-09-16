---
type: task
status: in_progress
id: task-issue-8
title: "issue #8: Web: QueryCacheService no debe reintentar 4xx determinísticos (404/401/403/429) y lastStatusCode debe reflejar el último intento"
assignee: Arggon
branch: feat/task-issue-8
parent: story-imported-issues
labels: [blazor, priority-medium, reliability]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T21:17:20.874Z"
issue: 8
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-8
---
Follow-up del change `storefront-public-read-hardening` (#305, PR #421).

## Problema

`QueryCacheService.ExecuteWithRetryAsync` reintenta **cualquier** excepción (RetryCount=2, backoff 1s/2s). Con el contrato uniforme de #305, una tienda desconocida genera hoy:

- products: 3 llamadas 404 + ~3s de backoff
- categories: 3 llamadas 404 + ~3s de backoff
- store branding: 3 llamadas 404 + ~3s de backoff

≈12 requests condenadas a fallar y ~6s de espera para renderizar el estado not-found. Un 429 además reintenta contra la ventana del limiter, garantizando 3 fallos más (y #365 ya pide honrar Retry-After para el carrito).

## Propuesta

1. Corto-circuitar reintentos para 4xx determinísticos (404, 400, 401, 403, 429): primer intento falla → surfear `QueryResult{IsError, StatusCode}` de inmediato.
2. `lastStatusCode` hoy persiste entre intentos: un 404 temprano seguido de un fallo no-HTTP reporta StatusCode=404 como "último intento". Resetear a `null` cuando el intento fallido no es `ApiException` (QueryCacheService.cs ~206-213), o documentar la semántica "último ApiException" en el doc comment.

## Criterios de aceptación

- [x] 404/400/401/403/429 no se reintentan; 5xx y errores de red sí
- [x] Semántica de `StatusCode` definida y probada para fallos mixtos
- [x] Test bUnit del estado not-found vía pipeline real sin backoff (hoy cuesta ~3s por los retries)
- [x] Cobertura del escenario "products Y categories ambos 404" (gap detectado en review)
- [ ] Relacionado: #365 (honrar Retry-After)

## Implementación (task-issue-8)

- `QueryCacheService.ExecuteWithRetryAsync`: los `ApiException` determinísticos (400/401/403/404/429) cortocircuitan el loop — primer fallo muestra QueryResult `FetchResult{IsError, StatusCode}` inmediato; 5xx y errores de red conservan el presupuesto completo de reintentos con backoff.
- `lastStatusCode` se resetea a `null` cuando el intento fallido no es `ApiException` (semántica "último intento", probada con fallos mixtos 500→network y network→404).
- Tests: `tests/ArggonStores.Web.Tests/Services/QueryCacheServiceRetryTest.cs` (teoría por status, 5xx/network → 3 intentos con backoff corto inyectado, reset de StatusCode, éxito tras 503) y `StorefrontNotFoundStateTest` actualizado: pipeline real 404 → exactamente 1 llamada, y nuevo escenario products+categories ambos 404 → 1 llamada cada uno.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #8

### 2026-09-16 @Arggon
Review verdict (coordinator): APPROVED. PR #112: corto-circuito de 4xx determinísticos (400/401/403/404/429) en el primer intento; 5xx/red conservan el presupuesto; lastStatusCode reseteado a null en fallo no-ApiException. Tests con RetryDelay inyectado; nota del coordinator: el default real era RetryCount=3 (no 2 como decía el body del ítem) — tests fijan valores explícitos. 857/857.
