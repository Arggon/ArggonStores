---
type: task
status: in_progress
id: task-issue-10
title: "issue #10: Web: extraer la composición del anuncio del listado de productos a un método puro (BuildProductListAnnouncement)"
assignee: Arggon
branch: feat/task-issue-10
parent: story-imported-issues
labels: [blazor, refactor, ux]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T15:08:37.629Z"
issue: 10
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-10
---
Seguimiento del code review de #304 (PR #416, hallazgo M5): `LoadProducts` en `src/blazor/ArggonStores.Web/Pages/Storefront.razor.cs` acumula fetch + guard de obsolescencia (`productsRequestId`) + clamp de deep-links + sync de URL + composición del anuncio. La composición del anuncio es una función pura de `(selectedCategoryId, categories, products)` enterrada en el método.

Propuesta:

- Extraer `BuildProductListAnnouncement()` (o expresión `switch`) que devuelva el texto según D3 del change archivado `2026-09-14-update-storefront-init-parallelism-and-filter-feedback`:
  - filtrado con nombre: `"{count} {producto|productos} en la categoría {name}."` (pluralización según conteo)
  - filtrado sin nombre (fallback defensivo): `"Productos filtrados por categoría ({count})."`
  - sin filtro: `"Mostrando todos los productos ({count})."`
- Beneficios: `LoadProducts` gana foco (SRP), la pluralización/lógica de texto se vuelve testeable sin render bUnit, y el ternario anidado desaparece.

Nota relacionada a evaluar en el mismo cambio (edge case de la revisión): dos categorías con el mismo nombre (IDs distintos) producirían texto idéntico → la live region no anunciaría el cambio. Es un problema de calidad de datos más que de código; decidir si se desambigua (p. ej. sufijo) o se documenta como comportamiento aceptado.

**Criterios de aceptación**

- [ ] La composición del anuncio vive en un método puro dedicado; `LoadProducts` solo lo invoca
- [ ] Unit tests nuevos del método puro cubren los 3 wordings + pluralización (sin bUnit)
- [ ] Los tests bUnit existentes de anuncio siguen verdes sin cambios semánticos
- [ ] `dotnet test` verde; cero cambio de texto observable


---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #10
