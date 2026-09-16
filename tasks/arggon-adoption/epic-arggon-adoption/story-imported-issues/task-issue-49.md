---
type: task
status: todo
id: task-issue-49
title: "issue #49: Web: extraer helper compartido para sumar cantidad reservada por producto (patrón duplicado en 4+ sitios)"
parent: story-imported-issues
labels: [priority-low, refactor]
created: "2026-09-16"
updated: "2026-09-16"
issue: 49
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
