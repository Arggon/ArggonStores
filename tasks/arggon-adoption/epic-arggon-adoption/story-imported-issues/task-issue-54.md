---
type: task
status: in_progress
id: task-issue-54
title: "issue #54: Storefront: copy ambiguo 'Mostrando todos los productos (N)' cuando hay búsqueda activa"
assignee: Arggon
branch: feat/task-issue-54
parent: story-imported-issues
labels: [blazor, ui]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T08:20:42.194Z"
issue: 54
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-54
---
### Problema
Con un término de búsqueda activo, el indicador del storefront dice "Mostrando **todos los productos** (N)" (detectado en el smoke test de #279, PR #347). Es ambiguo: no distingue "todo el catálogo" de "resultados de la búsqueda".

### Solución propuesta
- Ajustar el copy: con búsqueda activa usar "Mostrando resultados para '<término>' (N)" (o equivalente), y reservar "todos los productos" para el catálogo sin filtros.

### Verificación
- Test bUnit del copy con y sin búsqueda activa.

Origen: observación menor del smoke test de #279.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #54
