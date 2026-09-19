---
type: task
status: in_progress
id: task-issue-430
title: "issue #430: E2E: automatizar smoke de back/forward (popstate) de la paginación del storefront"
assignee: Arggon
branch: feat/task-issue-430
parent: story-imported-issues
labels: [tests, e2e, storefront]
created: "2026-09-18"
updated: "2026-09-19"
claimed_at: "2026-09-19T02:01:16.315Z"
issue: 430
worktree_path: /home/arggon/Projects/ArggonStores-task-issue-430
---

# issue #430: E2E: automatizar smoke de back/forward (popstate) de la paginación del storefront

### Problema
Follow-up de #311 (PR #429, change archivado `add-storefront-url-sync-bunit-coverage`, decisión D3 del design). El back/forward real del navegador (popstate) no es simulable en bUnit por diseño — el fake `NavigationManager` no puede recorrer el history stack — así que el único cubrimiento hoy es el smoke manual con Playwright CLI que se corrió al validar #311 (Siguiente → `?page=2`; Back → página 1 restaurada; búsqueda desde página 2 → sin `page`; Back tras búsqueda → sin página stale; deep link `?page=999` → reescrito a `?page=3`).

### Tareas
- [x] Test Playwright 1: back/forward entre `?page=2` y `?page=3` restaura el grid con una sola carga por traversal.
- [x] Test Playwright 2: replace semantics visibles en el history real — tras reset por búsqueda, Back desde la URL reseteada no vuelve a la página pre-reset.
- [x] Test Playwright 3: clamp de deep link fuera de rango (`?page=999` → `?page=3` en la barra).

### Contexto
- Automatizar como tests Playwright en `tests/ArggonStores.E2E.Tests` (ya existe infraestructura).
- La spec `e2e-testing` ya cubre el enfoque general; este issue acota el alcance a la URL-sync de paginación.
- Los datos del seed (`principal`, 51 productos / 3 páginas) alcanzan para los 3 escenarios sin fixtures nuevos.

### Acceptance
- [x] Los 3 escenarios de popstate de la paginación del storefront corren en `tests/ArggonStores.E2E.Tests` y quedan en verde.
- [x] `dotnet test tests/ArggonStores.E2E.Tests` (o el runner correspondiente) verde.

---
_Importado manualmente desde Arggon/ArggonStores#430 (creado post-importación del 2026-09-16)._
> imported from issue #430

### 2026-09-19 @Arggon
Implementado en tests/ArggonStores.E2E.Tests/StorefrontPaginationHistoryTests.cs (branch feat/task-issue-430, PR a dev por abrir). Los 3 escenarios del smoke manual de #311, automatizados con Playwright contra el stack real (AppHost testing, Chromium, anónimo — sin login, sin presión de LoginPolicy):

1. PageNavigation_BackForwardRestoresGrid_SingleLoadPerTraversal — Siguiente x2 (?page=2 → ?page=3), GoBack/GoForward: URL y counter restaurados ("Mostrando página N de 3"), el grid restaura el set exacto de productos por página y hay exactamente 1 request de /api/storefront/products por página en todo el journey (sin doble carga por traversal).
2. SearchReset_ReplaceSemantics_BackSkipsPreResetPage — búsqueda desde ?page=2 reescribe la entrada en el lugar (replace, sin page= en URL); Back desde la URL reseteada NO vuelve a ?page=2, el grid filtrado y el texto de búsqueda sobreviven sin reload (ventana de settle 800ms + conteo de requests: 1 solo fetch de búsqueda, 0 re-fetch de página 2).
3. DeepLink_OutOfRange_ClampedInAddressBar — ?page=999 reescribe la barra a ?page=3 una sola vez (1 request page=999 + 1 request page=3, sin loop), grid última página < 24 cards.

Evidencia de corridas: (a) dotnet test --filter StorefrontPaginationHistoryTests → 3/3 passed; (b) repetición → 3/3 passed; (c) suite E2E completa dotnet test tests/ArggonStores.E2E.Tests → 11/11 passed (8 pre-existing + 3 nuevos). dotnet build raíz: 0 errores. Stack levantado por E2EAppHostFixture y bajado limpio (sin contenedores/procesos residuales). Nota de diseño: los traversals back/forward son cache hits del query cache WASM (StaleTime 2 min), así que "una sola carga" se pina contando requests HTTP exactos (1 por página en la primera visita, 0 duplicados en traversals) + restauración del set exacto del grid; el contador nunca queda acoplado a la existencia del cache.

### 2026-09-19 @Arggon
PR abierto: Arggon/ArggonStores#454 (test(e2e): automate storefront pagination back/forward popstate smoke, base dev, head feat/task-issue-430).

### 2026-09-19 @Arggon
Review verdict (coordinator): APPROVED. PR #454 — 3 escenarios del smoke manual de #311 automatizados con Playwright real (GoBack/GoForward + WaitForURL/WaitForResponse + conteo exacto de requests por evento, desacoplado del cache WASM y documentado); fixture E2EAppHostFixture con teardown verificado; ×3 corridas verdes + suite E2E completa 11/11; anónimo (sin LoginPolicy). Mergeado en dev. Issue GH #430: cierre via roundtrip.
