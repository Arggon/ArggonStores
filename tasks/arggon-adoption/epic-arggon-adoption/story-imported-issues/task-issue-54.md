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

### Acceptance
- [x] Con búsqueda activa el anuncio dice "Mostrando resultados para '<término>' (N)." — nunca "todos los productos" (Storefront.razor.cs, product-list-live-region).
- [x] "Mostrando todos los productos (N)." reservado para el catálogo sin filtros (búsqueda y categoría vacías).
- [x] Copia por categoría sin cambios ("N productos en la categoría X."); la búsqueda tiene precedencia si ambos filtros están activos.
- [x] bUnit: test nuevo `ActiveSearch_AnnouncesResultsForTerm_ClearingRestoresAllProductsCopy` (con/sin búsqueda) y aserción del test stale-search actualizada. 38/38 Storefront tests green; suite Web.Tests completa green.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #54

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #169: el copy vive SOLO en el live-region sr-only (no hay header visible - hallazgo documentado); search activo ahora anuncia Mostrando resultados para 'termino' (N) con precedencia sobre categoria; unfiltered conserva el copy original. Test nuevo con seam de debounce determinista + assertion actualizada. Hallazgo para el body: si se quiere indicador VISIBLE de resultados de busqueda, es follow-up de UX.
