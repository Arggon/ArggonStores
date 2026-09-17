---
type: task
status: in_progress
id: task-issue-49
title: "issue #49: Web: extraer helper compartido para sumar cantidad reservada por producto (patrón duplicado en 4+ sitios)"
assignee: Arggon
branch: feat/task-issue-49
parent: story-imported-issues
labels: [priority-low, refactor]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T08:20:43.720Z"
issue: 49
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-49
---
### Problema
El patrón "sumar la cantidad reservada de un producto en el carrito, consciente del unit type" está duplicado en al menos 4 sitios con variaciones inconsistentes:

- `UnitProductModal.razor` — `Where(ProductId && UnitType == CartItem.UnitTypeUnit).Sum(i => i.Weight ?? i.Quantity)` (añadido en #283)
- `WeightEntryModal.razor` — filtra con el literal `"Weight"` (no la constante `CartItem.UnitTypeWeight`)
- `Storefront.razor.cs:~299` — filtro ProductId + UnitTypeWeight
- `CheckoutFacade.cs:147/212` — `Weight ?? Quantity`

### Solución propuesta
Extraer a `ArggonStores.Shared` (p. ej. `CartItemExtensions.ReservedAmount(this CartItem)`) o a un servicio de dominio del frontend un helper único que encapsule filtro + `Weight ?? Quantity`, y migrar los call sites. Reemplazar también el literal `"Weight"` por la constante.

### Nota
Diferido deliberadamente de #283 (ver su design.md, Non-Goals); este issue es el trigger si aparece un quinto call site.

### Verificación
- `dotnet test tests/ArggonStores.Web.Tests` verde tras la migración.
- Sin cambios de comportamiento observable.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #49

### Acceptance
- [x] Helper extraído: `ArggonStores.Shared/Cart/CartQuantityMath.cs` (estático, puro) con `ReservedQuantityFor`, `ReservedWeightFor`, `SumQuantityFor`, `SaleQuantity` y núcleo privado `SumFor` (punto único de clamp futuro para bug-issue-48).
- [x] Sitios migrados sin cambio de comportamiento: `UnitProductModal.razor` (inCartQty), `WeightEntryModal.razor` (inCartWeight; literal "Weight" reemplazado por `CartItem.UnitTypeWeight`), `Storefront.razor.cs` GetWeightMax, `CheckoutFacade.cs` MapSaleItems + MapPreviewItem.
- [x] Tests unitarios nuevos: `tests/ArggonStores.Web.Tests/Helpers/CartQuantityMathTest.cs` (14 tests: carrito vacío, sin match, línea única, múltiples líneas, weight vs unit, fallbacks).
- [x] `dotnet build` raíz sin errores; `dotnet test tests/ArggonStores.Web.Tests` 1035/1035 verde (2 fallos iniciales en InventoryPageTest debounce = flake conocido; verde en re-run aislado y completo).

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #170: los 5 sitios no eran identicos (fallback de Weight distinto por sitio: ?? Quantity / ?? 0 / ninguno / ?? 1) - por eso 4 wrappers nombrados sobre un nucleo SumFor unico en CartQuantityMath (Shared), que es el hook central para el clamp de bug-issue-48 (ola siguiente, sin clamp en este PR - extraccion pura). Literal Weight crudo corregido a constante. 14 tests nuevos; 1035/1035.
