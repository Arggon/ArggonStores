---
type: task
status: in_progress
id: task-issue-73
title: "issue #73: Unificar el idiom de hover de cards: shadow-sm/hover:shadow-lg vs shadow-card/hover:shadow-card-hover"
assignee: Arggon
branch: feat/task-issue-73
parent: story-imported-issues
labels: [blazor, refactor]
created: "2026-09-16"
updated: "2026-09-18"
claimed_at: "2026-09-18T21:46:42.285Z"
issue: 73
worktree_path: /home/arggon/Projects/ArggonStores-task-issue-73
---
### Problema
Tras #274 conviven dos idiom para cards con hover-lift:
- `shadow-sm hover:shadow-lg` (y `group-hover:shadow-lg`) en Orders, SalesHistory, Inventory, Homepage, StartSelling, ProductCard.
- `shadow-card hover:shadow-card-hover` en `Components/UI/Card.razor` y cards de marketplace (StoreSearch, StoreDetail).

### Propuesta
Consolidar en un solo patrón (preferible: el token `shadow-card`/`shadow-card-hover`, que es el nivel semántico del design system) y evaluar mover la receta repetida al componente `Card` compartido.

### Verificación
- grep de `hover:shadow-lg` en src/blazor sin resultados en cards.
- Smoke visual Playwright.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #73
