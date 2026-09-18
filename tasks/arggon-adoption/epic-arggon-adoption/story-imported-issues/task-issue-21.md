---
type: task
status: in_progress
id: task-issue-21
title: "issue #21: Refactor: migrar ProductCard al primitivo UI/Card (duplica layout de card con clases crudas)"
assignee: Arggon
branch: feat/task-issue-21
parent: story-imported-issues
labels: [refactor]
created: "2026-09-16"
updated: "2026-09-18"
claimed_at: "2026-09-18T23:12:06.097Z"
issue: 21
worktree_path: /home/arggon/Projects/ArggonStores-task-issue-21
---
### Problema
`Components/ProductCard.razor` duplica el layout de card con clases Tailwind crudas (`rounded-[1.75rem] bg-surface-container-lowest p-8 shadow-md`) en lugar de usar el primitivo `Components/UI/Card.razor`, que ya centraliza el patrón (tokens `shadow-card`, parámetro `Hover`, clase `card-spring`).

Detectado en el code review de #297 (PR #398): cuando la card vuelva a ser interactiva (detalle de producto, ver follow-up de #297), NO re-implementar hover/cursor inline; usar el primitivo (SRP/DRY).

### Alcance
- Migrar el contenedor de ProductCard a `UI/Card.razor`.
- Evaluar token `shadow-card` vs `shadow-md` actual (relacionado con #324, unificación del idiom de hover de cards).
- Sin cambios de comportamiento; bUnit existentes deben pasar.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #21
