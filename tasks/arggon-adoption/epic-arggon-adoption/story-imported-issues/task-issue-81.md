---
type: task
status: in_progress
id: task-issue-81
title: "issue #81: Test: cobertura bUnit de URL-sync y clamp de página en storefront"
assignee: Arggon
branch: feat/task-issue-81
parent: story-imported-issues
labels: [blazor, tests]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T02:21:40.924Z"
issue: 81
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-81
---
Follow-up de #268 (PR #307).

La sincronización de `?page=` con la URL quedó cubierta solo por smoke manual de Playwright. Agregar tests bUnit para:

- `ReadPageFromUri`: deep link `?page=3`, valores no numéricos/cero/negativos → página 1
- `SyncPageToUrl`: push para cambios de página del usuario, replace para resets programáticos (búsqueda/categoría/clamp), preservación de otros query params y fragmento
- `HandleLocationChanged`: back/forward restauran la página; propia navegación no dispara doble carga
- Clamp post-carga cuando `page > TotalPages` (deep link fuera de rango), sin loop

bUnit `NavigationManager` soporta simular navegación; es directamente testeable.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #81

### 2026-09-16 @Arggon
Specs citadas (migración OpenSpec → docs/specs/): **spec-storefront-catalog-pagination-119** (URL-sync y clamp de página en el catálogo storefront — el comportamiento a cubrir) y **spec-bunit-component-tests-019** (convenciones de la suite bUnit donde van estos tests). Este item es el ex change proposal openspec `add-storefront-url-sync-bunit-coverage`; el proposal nunca llegó al árbol de este fork (master/dev solo tienen changes/archive) y vivía como issue #81, por eso se trackedea aquí.
