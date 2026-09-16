---
type: task
status: in_progress
id: task-issue-9
title: "issue #9: API: auditar endpoints anónimos restantes sin rate limiting (antiforgery, refresh/logout, OAuth callback)"
assignee: Arggon
branch: feat/task-issue-9
parent: story-imported-issues
labels: [api, priority-medium, security]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T22:16:10.345Z"
issue: 9
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-9
---
Follow-up del review de seguridad de #305 (PR #421): la shared `PublicReadPolicy` cubre los GET anónimos de lectura, pero quedan superficies anónimas sin throttling (todas pre-existentes, no empeoradas por #305):

- `DELETE /api/storefront/carts/{id}` — ya tiene issue propio: #387
- `GET /api/account/antiforgery/token` — emite una cookie por llamada (vector de inflado de cookies)
- `POST /api/auth/refresh` y `POST /api/auth/logout`
- OAuth callback GET (`StoresController`)

## Propuesta

- [ ] Decidir presupuesto por endpoint (login/register ya tienen políticas propias; refresh/logout son candidatos a política estricta tipo LoginPolicy)
- [ ] Antiforgery token: evaluar límite + `Cache-Control: no-store`
- [ ] Revisar que ninguna ruta nueva quede fuera por atributo faltante (los nombres de política están como literales — ver issue de constantes)

Referencias: #374 (robustez operativa del rate limiting), #375 (extraer infra de Program.cs), #387 (DELETE cart).

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #9
