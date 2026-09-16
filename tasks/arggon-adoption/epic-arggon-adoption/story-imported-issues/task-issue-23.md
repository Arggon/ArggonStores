---
type: task
status: in_progress
id: task-issue-23
title: "issue #23: Security: agregar CSP estricta al frontend (staticwebapp.config.json) — desbloqueado por #296"
assignee: Arggon
branch: feat/task-issue-23
parent: story-imported-issues
labels: [security]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T23:41:17.369Z"
issue: 23
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-23
---
### Contexto
El issue #296 (self-hosting de fuentes + eliminación de scripts CDN) deja al frontend sin orígenes de terceros **excepto** el SDK de MercadoPago (`https://sdk.mercadopago.com/js/v2`, cargado dinámicamente desde `wwwroot/js/mercadopago.js`, con iframe del payment brick en `*.mercadopago.com`). Es el momento adecuado para una Content-Security-Policy estricta.

### Tareas
- [x] Definir CSP en `wwwroot/staticwebapp.config.json` vía `globalHeaders` (prod: Azure Static Web Apps)
- [x] Directivas: `script-src 'self' 'wasm-unsafe-eval' https://sdk.mercadopago.com` (Blazor WASM requiere `wasm-unsafe-eval`), `frame-src https://*.mercadopago.com`, `font-src 'self'`, `style-src 'self' 'unsafe-inline'` (Blazor inline styles), `connect-src 'self'` + orígenes de API
- [x] Manejar los inline scripts restantes si quedan (nonces/hashes) — al día de hoy solo queda un `<script type="importmap">` vacío
- [x] Considerar `Cache-Control: public, max-age=31536000, immutable` para `/fonts/*` (review de #296)
- [ ] Opcional (SKIP - fuera de alcance): subsetting de `material-symbols-outlined.woff2` (3.98 MB → solo glifos usados, ~42 archivos razor) con `pyftsubset`

### Referencias
- Design de #296: riesgo residual aceptado (MercadoPago), CSP preparada
- [MDN CSP](https://developer.mozilla.org/en-US/docs/Web/HTTP/CSP), Blazor WASM + CSP `wasm-unsafe-eval`

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #23

### 2026-09-16 @Arggon
Review verdict (coordinator): APPROVED. PR #125: CSP verificada con emulador real de SWA CLI (header servido tal cual + fonts immutable), sin esquemas sueltos en connect-src; wss de SignalR cubierto por matching CSP3 (wss↔https). importmap vacío eliminado (cero inline scripts → sin necesidad de nonces). Cache-Control immutable en /fonts/*. Doc de testing local con swa start en deploy.md. Follow-up archivado: aserción CI de headers servidos + opción de pin de FQDN.
