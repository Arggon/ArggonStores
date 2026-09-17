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

- [x] La composición del anuncio vive en un método puro dedicado; `LoadProducts` solo lo invoca
- [x] Unit tests nuevos del método puro cubren los 3 wordings + pluralización (sin bUnit)
  _(nota: PR #169 añadió un cuarto wording — búsqueda activa `"Mostrando resultados para '{término}' ({n})."` — con precedencia sobre los demás; los tests puros lo cubren junto a los 3 originales, la pluralización, el término recortado y el fallback defensivo)_
- [x] Los tests bUnit existentes de anuncio siguen verdes sin cambios semánticos
- [x] `dotnet test` verde; cero cambio de texto observable


---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #10

### 2026-09-17 @Arggon
Implemented on feat/task-issue-10. Note: the item body predates PR #169, which rewrote the announcement copy to be search-aware ('Mostrando resultados para "{term}" ({count}).' with precedence over category/all wordings). The extraction preserves the CURRENT post-#169 copy byte-identically, not the 3 wordings listed here; pure tests now cover all 4 wordings + pluralization + term trimming + the defensive fallback. Review-note decision: duplicate category names (distinct ids) yielding identical text is DOCUMENTED AS ACCEPTED behavior (see remarks on ProductListAnnouncement.BuildProductListAnnouncement) — disambiguation was rejected because it would change observable text, violating the 'zero observable text change' criterion; it is a data-quality concern for store authoring. Test evidence: new pure suite ProductListAnnouncementTests (no bUnit); full Web.Tests green 1204/1204; one transient failure of InventoryPageTest.DebouncedSearch_RapidKeystrokes_FiresSingleLoadAfterQuietPeriod (WaitUntil real-time polling flake family) reproduced once, then passed isolated on both this branch and the dev baseline — pre-existing, unrelated to this change.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #187: el body estaba stale (3 wordings -> 4 desde #169, search-aware); extraccion a metodo puro BuildProductListAnnouncement con la precedencia original (search > sin filtro > fallback id-no-resuelto > categoria nombrada), output byte-identico, caso dos-categorias-homominimas documentado como aceptado (desambiguar violaria cero-cambio-observable). 20 casos puros sin bUnit + tests de pagina de #169 verdes. 1204/1204. Hallazgo: InventoryPageTest.DebouncedSearch sigue con polling de wall-clock - portarle el seam de #158 es follow-up.
