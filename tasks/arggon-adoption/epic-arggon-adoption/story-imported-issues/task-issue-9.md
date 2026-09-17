---
type: task
status: done
id: task-issue-9
title: "issue #9: API: auditar endpoints anónimos restantes sin rate limiting (antiforgery, refresh/logout, OAuth callback)"
assignee: Arggon
branch: feat/task-issue-9
parent: story-imported-issues
labels: [api, priority-medium, security]
created: "2026-09-16"
updated: "2026-09-16"
issue: 9
---
Follow-up del review de seguridad de #305 (PR #421): la shared `PublicReadPolicy` cubre los GET anónimos de lectura, pero quedan superficies anónimas sin throttling (todas pre-existentes, no empeoradas por #305):

- `DELETE /api/storefront/carts/{id}` — ya tiene issue propio: #387
- `GET /api/account/antiforgery/token` — emite una cookie por llamada (vector de inflado de cookies)
- `POST /api/auth/refresh` y `POST /api/auth/logout`
- OAuth callback GET (`StoresController`)

## Propuesta

- [x] Decidir presupuesto por endpoint (login/register ya tienen políticas propias; refresh/logout son candidatos a política estricta tipo LoginPolicy) — `POST /api/auth/refresh`, `POST /api/auth/logout`, `POST /api/account/refresh`, `POST /api/account/logout` comparten `LoginPolicy` (5/15min por IP), igual que password-reset
- [x] Antiforgery token: evaluar límite + `Cache-Control: no-store` — nueva `AntiforgeryPolicy` (sliding window 10/60s por IP) + `Cache-Control: no-store` y `Pragma: no-cache`
- [x] Revisar que ninguna ruta nueva quede fuera por atributo faltante (los nombres de política están como literales — ver issue de constantes) — auditoría completa `[AllowAnonymous]` hecha; hueco extra encontrado: OAuth callback GET ahora con `PublicReadPolicy`; webhook MercadoPago y DELETE cart quedan como hallazgos (fuera de alcance)
- [x] OAuth callback GET (`GET /api/stores/settings/mercadopago/oauth/callback`) — `PublicReadPolicy` (100/60s por IP): es un redirect de handshake, no hay secreto que brute-forear
- [x] Presupuesto no bloquea silent-refresh normal: access token 2h → ~1 refresh/sesión/2h por IP, muy por debajo de 5/15min

Referencias: #374 (robustez operativa del rate limiting), #375 (extraer infra de Program.cs), #387 (DELETE cart).

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #9

### 2026-09-16 @Arggon
Review verdict (coordinator): APPROVED. PR #118: auditoría completa — antiforgery → AntiforgeryPolicy sliding 10/60s + no-store/no-cache; refresh/logout (account y auth) → LoginPolicy 5/15min reutilizada (1 refresh/2h por sesión vs 5 permits: sin lockout de silent-refresh); OAuth callback → PublicReadPolicy. 995/995 Api.Tests con tests de 429+Retry-After y uso normal bajo el límite. Hallazgo para follow-up: POST /api/webhooks/mercadopago anónimo sin throttle (deliberado aquí: rechazar retries legítimos de MP sería peor; la defensa primaria es la firma).

### 2026-09-16 @Arggon
Observación operacional (coordinator, smoke E2E post-merge): cada hard page load del WASM consume ~3 requests a GET /api/account/antiforgery/token, así que AntiforgeryPolicy (10/60s per-IP) permite ~3-4 recargas plenas por minuto por IP antes de 429. El smoke automatizado las vio; uso real humano está lejos del presupuesto. El 429 degrada correctamente al gate de login (sin colgado). Si telemetría futura muestra 429 en usuarios reales, subir a 20-30/60s es el ajuste de una línea.
