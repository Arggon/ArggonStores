---
type: task
status: in_progress
id: task-issue-432
title: "issue #432: Storefront: evaluar normalizar la URL en catálogos vacíos (remover ?page cuando TotalPages == 0)"
assignee: Arggon
parent: story-imported-issues
labels: [storefront]
created: "2026-09-18"
updated: "2026-09-19"
claimed_at: "2026-09-19T02:00:45.149Z"
issue: 432
---
# issue #432: Storefront: evaluar normalizar la URL en catálogos vacíos (remover ?page cuando TotalPages == 0)

### Problema
Decisión D4 del design de #311 (PR #429, change archivado `add-storefront-url-sync-bunit-coverage`). El clamp post-carga solo opera con `TotalPages >= 1`; en una tienda sin productos, un deep link `?page=5` deja la URL intacta y muestra el estado vacío. La spec `storefront-catalog-pagination` lo especifica explícitamente:

> **Zero-page store ignores an out-of-range page parameter** — the catalog SHALL show the empty catalog state without pagination controls and SHALL NOT rewrite the URL or reload.

Fijado por `DeepLink_ZeroPageStore_ShowsEmptyState_WithoutUrlRewrite`. Es correcto y no-loop, pero la URL compartida conserva un `page` inerte.

### Tareas (a decidir)
- [x] Decidir si un catálogo vacío debería normalizar la URL (remover `?page`, con replace) al cargar:
  - **Pros**: URLs compartibles limpias; simetría con la regla de "página 1 remueve el parámetro".
  - **Contras**: cambia comportamiento especificado en la spec (delta spec + cambiar el test que hoy lo pina); una URL `?page=5` para un catálogo que luego se re-llena tendría que re-clampear de todos modos.
- [ ] Si el veredicto es "sí" (NO APLICA — veredicto: no): implementar como change OpenSpec propio (delta del scenario "Zero-page store ignores an out-of-range page parameter" + ajuste del test `DeepLink_ZeroPageStore_...` y del guard `TotalPages >= 1`).
- [x] Si el veredicto es "no": cerrar el issue de GitHub referenciando la decisión — la spec actual ya documenta el comportamiento elegido. (Veredicto NO, 2026-09-19, ver comment.)

### Acceptance
- [ ] Decisión documentada (con registro en este ítem) y ejecutada el camino elegido.

---
_Importado manualmente desde Arggon/ArggonStores#432 (creado post-importación del 2026-09-16)._
> imported from issue #432

### 2026-09-19 @Arggon
DECISION (coordinator, 2026-09-19): NO — mantener el comportamiento especificado (Zero-page store ignores an out-of-range page parameter; sin reescritura de URL). Fundamentos: (1) la spec storefront-catalog-pagination pinea este comportamiento deliberadamente (decisión D4 de #311) con test dedicado (DeepLink_ZeroPageStore_ShowsEmptyState_WithoutUrlRewrite) — cambiarlo requiere delta spec + revertir un contrato recién especificado sin evidencia de necesidad; (2) el beneficio es cosmético (URL compartible más limpia en una tienda SIN productos — caso raro); (3) el contra es real: una URL ?page=5 para un catálogo que luego se re-llena tendría que re-clampear igual, y la reescritura añade una navegación replace en el path de arranque del estado vacío. Si el feedback de usuarios alguna vez lo pide, reabrir como change OpenSpec con delta del scenario.
