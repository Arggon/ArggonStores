---
type: task
status: in_progress
id: task-issue-51
title: "issue #51: API: endurecer enriquecimiento de UnitType en CartService (scoping por store, fallback de producto eliminado, proyección)"
assignee: Arggon
branch: feat/task-issue-51
parent: story-imported-issues
labels: []
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T00:19:04.862Z"
issue: 51
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-51
---
### Problema
Follow-ups de la review de #282 (PR #354), no bloqueantes:

1. `GetUnitTypesByProductIdAsync` llama a `_productRepository.GetByIdsAsync` **sin scoping por store**, a diferencia del path de upsert que usa `GetProductAvailabilityAsync` (store-scoped). Impacto práctico nulo (el carrito ya se valida como perteneciente al store y solo se lee el unit type), pero es inconsistente.
2. Si un producto fue eliminado entre la escritura y la lectura del carrito, `MapCart` hace fallback silencioso a `"Unit"` (`GetValueOrDefault(..., CartItem.UnitTypeUnit)`) — comportamiento implícito no documentado en el DTO.
3. `GetByIdsAsync` carga agregados `Product` completos para leer una sola columna; si la lectura de carritos se vuelve caliente, convendría una proyección (`Id, UnitType`).

### Solución propuesta
- Scoping por store en la búsqueda de productos del read path (o reutilizar availability).
- Documentar (XML doc del DTO y/o spec) el fallback para productos inexistentes.
- Evaluar proyección liviana para el unit type si hay evidencia de carga.

### Verificación
- Test: producto de otro store no filtra unit type vía cart GET.
- Test: comportamiento definido y documentado para línea con producto eliminado.

### Acceptance
- [x] Read path del unit type store-scoped: nuevo `IProductRepository.GetUnitTypesByProductIdsAsync(storeId, productIds)` (proyección `ProductUnitType(ProductId, UnitType)`, solo activos vinculados al store vía `StoreProduct` activo) usado por `CartService.GetUnitTypesByProductIdAsync` — ya no llama a `GetByIdsAsync`.
- [x] Proyección liviana: la query selecciona solo `Id` y `UnitType` (sin materializar agregados `Product` ni `Include(Category)`).
- [x] Contrato para producto eliminado/delistado documentado: XML doc en `EcommerceCartItemDto.UnitType` y en `CartService.GetUnitTypesByProductIdAsync`; la línea sobrevive con totales persistidos y fallback display-only a `"Unit"`.
- [x] Tests: `GetCartById_UnitTypeLookup_IsScopedToCartStore`, `GetCartById_ProductDeletedBetweenWriteAndRead_FallsBackToUnit` (unit); `GetCartById_ProductDelistedFromStore_FallsBackToUnit` (PostgreSQL integration, verificación "producto de otro store no filtra"); regresión `GetCartById_PopulatesUnitTypeFromProduct` / `UpsertCart_Response_PopulatesUnitTypeFromProduct` verdes.
- [x] Caps de línea/cantidad y pipeline de validación de upsert intactos (no tocados); `dotnet build` ok; Api.Tests 1017/1017, Web.Tests 928/928.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #51

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #136: lookup de UnitType ahora store-scoped vía nuevo GetUnitTypesByProductIdsAsync (solo productos activos con StoreProduct activo en la tienda del carrito — mismo semántica que upsert), proyección mínima AsNoTracking sin Include, y fallback de producto eliminado/inactivo hecho contrato explícito (línea sobrevive, Unit display-only, totales persistidos intactos — decisión correcta para read path). Tests unit + integración con delisting real en PostgreSQL. 1017/1017.
