---
type: task
status: todo
id: task-issue-432
title: "issue #432: Storefront: evaluar normalizar la URL en catálogos vacíos (remover ?page cuando TotalPages == 0)"
parent: story-imported-issues
labels: [storefront]
created: "2026-09-18"
updated: "2026-09-18"
issue: 432
---

# issue #432: Storefront: evaluar normalizar la URL en catálogos vacíos (remover ?page cuando TotalPages == 0)

### Problema
Decisión D4 del design de #311 (PR #429, change archivado `add-storefront-url-sync-bunit-coverage`). El clamp post-carga solo opera con `TotalPages >= 1`; en una tienda sin productos, un deep link `?page=5` deja la URL intacta y muestra el estado vacío. La spec `storefront-catalog-pagination` lo especifica explícitamente:

> **Zero-page store ignores an out-of-range page parameter** — the catalog SHALL show the empty catalog state without pagination controls and SHALL NOT rewrite the URL or reload.

Fijado por `DeepLink_ZeroPageStore_ShowsEmptyState_WithoutUrlRewrite`. Es correcto y no-loop, pero la URL compartida conserva un `page` inerte.

### Tareas (a decidir)
- [ ] Decidir si un catálogo vacío debería normalizar la URL (remover `?page`, con replace) al cargar:
  - **Pros**: URLs compartibles limpias; simetría con la regla de "página 1 remueve el parámetro".
  - **Contras**: cambia comportamiento especificado en la spec (delta spec + cambiar el test que hoy lo pina); una URL `?page=5` para un catálogo que luego se re-llena tendría que re-clampear de todos modos.
- [ ] Si el veredicto es "sí": implementar como change OpenSpec propio (delta del scenario "Zero-page store ignores an out-of-range page parameter" + ajuste del test `DeepLink_ZeroPageStore_...` y del guard `TotalPages >= 1`).
- [ ] Si el veredicto es "no": cerrar el issue de GitHub referenciando la decisión — la spec actual ya documenta el comportamiento elegido.

### Acceptance
- [ ] Decisión documentada (con registro en este ítem) y ejecutada el camino elegido.

---
_Importado manualmente desde Arggon/ArggonStores#432 (creado post-importación del 2026-09-16)._
> imported from issue #432
