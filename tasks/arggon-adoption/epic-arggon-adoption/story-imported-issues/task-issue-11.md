---
type: task
status: in_progress
id: task-issue-11
title: "issue #11: Tests: consolidar helpers de gating y quiescencia de storefront (duplicación StorefrontPageTest/StorefrontPaginationTest)"
assignee: Arggon
branch: feat/task-issue-11
parent: story-imported-issues
labels: [refactor, tests]
created: "2026-09-16"
updated: "2026-09-18"
claimed_at: "2026-09-18T21:46:38.464Z"
issue: 11
worktree_path: /home/arggon/Projects/ArggonStores-task-issue-11
---
Seguimiento del code review de #304 (PR #416, hallazgos M4/N6/N4/N5): los tests de respuestas obsoletas de storefront introdujeron ~90 líneas de helpers de fixtures en `StorefrontPageTest.cs` (148-219) que duplican la forma de los helpers de gating de `StorefrontPaginationTest.cs` (`SetupPagedProductsForPage`/`SetupDelayedProductsForPage`), y el bloque de construcción de `QueryResult<PaginatedResponse<...>>` está copiado 6 veces en el archivo.

Propuesta:

- Unificar en un hogar único (p. ej. `StorefrontPaginationTest` como dueño declarado de "staleness/cancellation semantics", o una clase base/helper compartido alineado con `StorefrontTestFixtures`):
  - un builder `MakeProductPage(params StorefrontProductDto[])` para el `QueryResult<PaginatedResponse<>>`
  - helpers de setup gated/inmediato parametrizados por matcher (categoría / búsqueda / página) en vez de 4-6 combinaciones copiadas
- Nombrar el idioma de quiescencia: `cut.WaitForAssertion(() => cut.Render())` (usado en `StorefrontPageTest.cs:865, 911, 962` y `StorefrontPaginationTest.cs:361`, y preexistente en `:297, :322`) es load-bearing — drena el trabajo encolado del renderer FIFO antes de los asserts siguientes, pero se lee como no-op. Extraer un helper `PumpUntilStaleResponseSettles()`/`WaitForQuiescence()` con comentario que explique por qué hace determinista el test.
- Opcional (N5): `CountProductCalls` lee `i.Arguments[1]` posicionalmente; un `It.Is<string?>(t => t == term)` sobrevive reordenamientos de firma.

**Criterios de aceptación**

- [x] Un solo hogar para los helpers de gating de storefront; cero bloques duplicados de construcción de `QueryResult<PaginatedResponse<>>` en los archivos de test de storefront
- [x] Helper nombrado para el patrón de quiescencia, usado por todos los sitios actuales (incluidos los preexistentes de paginación)
- [x] Los 6 tests de respuestas obsoletas (paging, select, clear, search, back/forward + cancelación) siguen verdes: `dotnet test tests/ArggonStores.Web.Tests --filter "FullyQualifiedName~Stale"` y suite completa verde
- [x] Sin flakiness: suite corrida 3 veces consecutivas sin fallos


---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #11
