---
type: task
status: todo
id: task-issue-81
title: "issue #81: Test: cobertura bUnit de URL-sync y clamp de página en storefront"
parent: story-imported-issues
labels: [blazor, tests]
created: "2026-09-16"
updated: "2026-09-16"
issue: 81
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
