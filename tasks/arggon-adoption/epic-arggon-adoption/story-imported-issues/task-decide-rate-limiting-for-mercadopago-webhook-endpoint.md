---
type: task
status: in_progress
id: task-decide-rate-limiting-for-mercadopago-webhook-endpoint
title: Decide rate limiting for MercadoPago webhook endpoint
assignee: Arggon
branch: feat/task-decide-rate-limiting-for-mercadopago-webhook-endpoint
parent: story-imported-issues
labels: [security]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T17:59:16.015Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-decide-rate-limiting-for-mercadopago-webhook-endpoint
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-decide-rate-limiting-for-mercadopago-webhook-endpoint.md
  Leaves live only under a story. id is the filename stem: task-decide-rate-limiting-for-mercadopago-webhook-endpoint.
  CLI `arggon create task decide-rate-limiting-for-mercadopago-webhook-endpoint` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Decide rate limiting for MercadoPago webhook endpoint

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] Decision implemented: option (b) — generous `WebhookPolicy` (100 requests per 60-second sliding window, per client IP) bound to `POST /api/webhooks/mercadopago` via `[EnableRateLimiting(RateLimitPolicies.Webhook)]` (sliding window chosen over fixed to avoid the 2x burst at window edges, matching Order/Antiforgery/PublicRead).
- [ ] Signature validation documented as the PRIMARY defense in code comments and `docs/specs/spec-rate-limiting-087.md`; the limiter is a secondary flood cap only.
- [ ] Legitimate MercadoPago re-deliveries stay under the budget (200): `dotnet test tests/ArggonStores.Api.Tests --filter "FullyQualifiedName~WebhookRateLimitTests"` green (3 tests: normal retries pass, flood gets 429 + Retry-After + standard rejection body, partitions are per client IP).
- [ ] `RateLimiting:Webhook` config section added to `appsettings.json` (100/60 defaults) and raised to 10000/60 in `appsettings.Testing.json` so existing webhook behavior tests are unaffected.
- [ ] `dotnet build` green at root; full `dotnet test tests/ArggonStores.Api.Tests` green.

## Notes

### 2026-09-16 @Arggon
Origen: auditoría de task-issue-9 (PR #118). POST /api/webhooks/mercadopago es anónimo y no tiene rate limiting — deliberadamente no se limitó allí porque rechazar retries legítimos de MercadoPago rompería la conciliación de pagos; la defensa primaria es la validación de firma del webhook. Decidir producto: (a) dejar sin límite documentando la firma como única defensa, (b) límite generoso alto (p.ej. 100-300/min per-IP) que tolera retries masivos legítimos pero corta flood, o (c) límite solo sobre respuestas inválidas (repeat-offender penalty). No limitar sin revisar SLAs de reintento de MP.

### 2026-09-17 @Arggon
DECISION (producto, via coordinator): opcion (b) - rate limit generoso per-IP de 100/min sobre el webhook. Los reintentos legitimos de MP quedan holgados; floods por IP acotados con 429 (MP reintenta despues). La firma sigue siendo la defensa primaria. Implementar con el patron existente + test.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #196: WebhookPolicy sliding 100/60s per-IP (justificado: reintentos bursty no interactivos - evita el burst 2x del fixed window en los bordes), constante segun patron #165, firma documentada como defensa primaria en controller/registro/spec 087 (5 escenarios nuevos). Testing override 10000/60 para independencia de suites. 1054/1054.
