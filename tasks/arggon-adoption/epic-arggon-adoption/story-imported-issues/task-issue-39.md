---
type: task
status: in_progress
id: task-issue-39
title: "issue #39: API: robustez operativa del rate limiting storefront (partición global sin proxies, prune O(n), validación de token fuera del limiter)"
assignee: Arggon
branch: feat/task-issue-39
parent: story-imported-issues
labels: [security]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T20:30:54.435Z"
issue: 39
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-39
---
Follow-ups del code review de seguridad de #288 (PR de `add-storefront-order-rate-limiting`). No son bypass del control, son robustez/DoS:

1. **ALTO (operacional)** — Con `ForwardedHeaders:KnownProxies` vacío en producción, todos los clientes caen en una única partición (IP del ingress): 10 órdenes/min globales bloquean el checkout de todo el storefront. Mitigación: fail-fast en startup fuera de Development cuando se espera proxy, o config obligatoria en AppHost/publish, o alerta en runtime cuando todas las particiones resuelven a la misma IP.
2. **MEDIO** — El prune de particiones es O(n) por request cuando el diccionario supera 1000 entradas (rotación de IPv6 lo mantiene sobre el umbral). Mitigación: muestreo aleatorio de K entradas, timer periódico o `IMemoryCache` con `SizeLimit`.
3. **MEDIO** — `TryGetValidatedOrderToken` consulta la BD en la partition function, ANTES de que el limiter decida: un request con token basura consume una query a PostgreSQL y recién después aplica el límite de 30/15min por IP. Con rotación de IPs la carga a la BD escala sin throttling. Mitigación: caché negativa de TTL corto (1-5s) o pre-limiter barato por IP antes de validar.
4. **BAJO** — `Retry-After` del fallback reporta la ventana del token (60s) aunque el rechazo venga del limiter de IP (15 min): el usuario reintenta en vano. Mitigación: propagar `RetryAfterMetadata` desde el limiter que rechazó en `NonOwningChainedRateLimiter`.
5. **BAJO** — Documentar que con IPs distribuidas el rate limit por IP es limitación conocida (sin CAPTCHA/proof-of-work), OWASP API4.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #39
