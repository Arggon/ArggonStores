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

## Acceptance

Gap table (finding → status at task start → resolution in this PR):

| # | Finding | Status at start | Resolution |
|---|---------|-----------------|------------|
| 1 | ALTO — no trusted proxies in production collapses all clients into one partition | PARTIALLY open: partition keying is already proxy-aware (Forwarded Headers Middleware + explicit trusted proxies, `ForwardedHeadersRateLimitTests`), and startup logged a warning | **Implemented** — outside Development, startup now FAILS with an actionable error when no trusted proxies are configured, unless `ForwardedHeaders:AllowMissingKnownProxies=true` explicitly acknowledges a direct-exposed deployment. Documented in `docs/deploy.md` and spec-rate-limiting-087. |
| 2 | MEDIO — prune sweep is O(n) per request above the entry threshold | OPEN — idle-prune existed (growth bounded) but the sweep was a full O(n) enumeration per new partition | **Implemented** — sweep gated to at most one run per 1s interval (`PruneIdleLimiters`), O(1) per request. Also added `RateLimiting:StorefrontPaymentPreference:Ip:WindowSeconds` (symmetric with the token window). Pinned by `StorefrontPaymentPreferenceLimiterStoreTests`. |
| 3 | MEDIO — token validation queries PostgreSQL before the limiter decides; garbage tokens hit the DB per request | PARTIALLY open: positive results cached 5 min; negatives deliberately uncached | **Implemented** — short-TTL (2s) negative cache in `OrderTokenPartitionValidator`; a repeated invalid token now costs one query per TTL window. A token created within the TTL still works (endpoint validates; only its partition falls back to the IP). Residual: a flood of DISTINCT garbage tokens still queries once per token — bounded by the per-IP limiter only at rejection time; flagged for follow-up if it ever materializes. Pinned by `OrderTokenPartitionValidatorTests` (query-count via `DbCommandInterceptor`). |
| 4 | BAJO — Retry-After reports the token window when the rejection came from the IP limiter | ADDRESSED by PR #147 — `NonOwningChainedRateLimiter` returns the rejecting lease (fixed-window IP limiter emits `RetryAfter` metadata) and `OnRejected` prefers lease metadata | **Pinned with tests** — `IpWindowRejection_ReportsIpWindowNotTokenWindow` (end-to-end: IP window 2 min vs token 60 s → Retry-After in (61,120]) and `NonOwningChainedRateLimiterTests`. Also hardened: the chain now runs the IP limiter FIRST — sliding-window leases do NOT replenish on dispose, so the old token-first order permanently lost a token permit on every IP rejection; IP-first keeps rejections from consuming sliding budget and surfaces the IP lease's Retry-After naturally. |
| 5 | BAJO — document the per-IP limitation (OWASP API4) | OPEN | **Documented** — known-limitation paragraph in `docs/specs/spec-rate-limiting-087.md` (distributed sources get per-address budgets; no CAPTCHA/proof-of-work behind the limiter) and the single-partition collapse note in `docs/deploy.md`. |

Verification: `dotnet build` green at root; `tests/ArggonStores.Api.Tests` green (new suites: `ForwardedHeadersStartupGuardTests`, `OrderTokenPartitionValidatorTests`, `StorefrontPaymentPreferenceLimiterStoreTests`, `NonOwningChainedRateLimiterTests`, plus the end-to-end Retry-After pin); existing rate-limit suites unchanged and green.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED CON GATE DE DEPLOY. PR #209: tabla de gaps honesta - (1) ALTO: fail-fast fuera de Development sin KnownProxies/KnownNetworks con opt-out AllowMissingKnownProxies; (2) prune gated a <=1/seg (O(1) por request); (3) cache NEGATIVA de 2s para tokens invalidos (query count pinneado con DbCommandInterceptor); (4) Retry-After ya lo resolvia #147 - pinnneado end-to-end; (5) limitacion per-IP documentada (OWASP API4). HALLAZGO BCL: las leases sliding NO reponen al disponer - la cadena token-first perdia un permiso permanente por cada rechazo IP; swap a IP-first (fixed-window hace rollback correcto). 1069/1069. GATE: el proximo deploy a master FALLARA el arranque si ForwardedHeaders:KnownNetworks no esta definido (o opt-out) - el pipeline no define esa variable hoy; coordinar antes de sincronizar master.
