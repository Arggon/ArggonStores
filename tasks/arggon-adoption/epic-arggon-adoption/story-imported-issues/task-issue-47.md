---
type: task
status: in_progress
id: task-issue-47
title: "issue #47: API: limitar número de líneas por request en CartService.UpsertCartAsync"
assignee: Arggon
branch: feat/task-issue-47
parent: story-imported-issues
labels: [enhancement]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T23:41:18.562Z"
issue: 47
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-47
---
### Problema
`CartService.UpsertCartAsync` (src/api/ArggonStores.Application/Cart/CartService.cs ~línea 74) solo valida `Count == 0`. Un payload con miles de líneas (cada una con lookup en `GetProductAvailabilityAsync`) permite amplificar trabajo por request.

### Contexto
Descubierto en code review de seguridad del PR #360 (issue #285): al relajar la granularidad de peso a 2 decimales los carritos pueden tener más líneas fraccionadas, lo que agrava la amplificación.

### Sugerencia
Validar un máximo razonable de líneas (p. ej. 100–200) con `Error.Validation`, consistente con el estilo de las demás validaciones del servicio.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #47
