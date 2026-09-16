---
type: task
status: in_progress
id: task-issue-40
title: "issue #40: API: no devolver ex.Message a clientes anónimos en BadRequest"
assignee: Arggon
branch: feat/task-issue-40
parent: story-imported-issues
labels: [security]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T15:44:46.475Z"
issue: 40
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-40
---
Follow-up from the #287 code review (seguridad, LOW, preexistente).

`StorefrontController.CreatePaymentPreference` (y paths anónimos similares) devuelve `BadRequest(ex.Message)` con mensajes de excepciones internas (`DomainValidationException`, `InvalidOperationException`) a clientes no autenticados.

**Proposal:** mapear a mensajes genéricos aptos para el cliente y loguear el detalle server-side.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #40
