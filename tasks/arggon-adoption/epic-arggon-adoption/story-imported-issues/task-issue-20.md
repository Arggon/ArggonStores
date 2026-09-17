---
type: task
status: in_progress
id: task-issue-20
title: "issue #20: Storefront: página de detalle de producto (/product/{id}) — opción B de #297"
assignee: Arggon
branch: feat/task-issue-20
parent: story-imported-issues
labels: [enhancement, ecommerce]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T00:48:21.458Z"
issue: 20
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-20
---
### Contexto
Durante #297 se decidió (opción A) quitar la false affordance del ProductCard y diferir la navegación a detalle. Hoy **no existe** ninguna ruta de detalle de producto (`/product/{id}`); las únicas rutas de detalle son de tienda.

### Alcance propuesto
- Página `ProductDetail.razor` con `@page "/product/{Id}"` (+ patrón oficial: https://learn.microsoft.com/en-us/aspnet/core/blazor/fundamentals/routing).
- Evaluar si falta un endpoint GET de producto por id en la API storefront (mayor costo real).
- Hacer el ProductCard navegable envolviéndolo en `<a>` (semántica de link, clic-medio gratis) — ahí el `cursor-pointer` vuelve a ser correcto y se revisita el requerimiento "No False Clickability Affordances" de `storefront-product-card`.
- Diseño de la página: imágenes, precio, unidad, stock, add-to-cart.

### Referencias
- Comentario de validación en #297: https://github.com/Arggon/ArggonStores/issues/297#issuecomment-5641250567
- Docs: Blazor routing y navigation (Microsoft Learn).

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #20

### Acceptance
- [x] `ProductDetail.razor` en `@page "/product/{Id}"` (MarketplaceRoute, PublicLayout), con store context vía `?store=` (subdomain) porque el GET por id es store-scoped (issue #27).
- [x] Endpoint GET por id ya existía (`IStorefrontService.GetStorefrontProductAsync` → `GET /api/storefront/products/{id}?subdomain=`); no se agregaron endpoints nuevos.
- [x] Página: placeholder visual (ProductEmoji — el DTO público no trae imagen), nombre, categoría, precio/unidad (`FormatMoney` + `GetUnitLabel`), descripción, semántica de stock (Disponible/Agotado, restante para peso) y add-to-cart.
- [x] Add-to-cart por el MISMO `IStorefrontCartState` (SetSubdomain + InitializeAsync, como Storefront.razor): unidad → stepper entero; peso → QuantityStepper 0.1 input / 0.5 botones, tope = stock − en-carrito.
- [x] ProductCard navegable envuelto en `<a>` cuando recibe `Href` (clic-medio gratis, botón Agregar con stopPropagation); Storefront.razor pasa `/product/{id}?store={subdomain}` — sin tocar el code-behind de búsqueda.
- [x] Producto inexistente → EmptyState "Producto no encontrado" (mismo patrón StoreNotFound); 404 distinguido de errores transitorios.
- [x] Tests bUnit: render de datos, add-to-cart (unidad/peso, misma instancia de cart), not-found, agotado, wiring de navegación (card y grid). Suite Web.Tests completa: 952/952 verdes.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #142: /product/{Id} con contexto de tienda por query (el GET es subdomain-scoped — decisión correcta y documentada), misma cart state singleton con SetSubdomain, QuantityStepper 0.5 para weight con cap de stock-menos-en-carrito igual al catálogo, not-found y load-error con EmptyState, y opción B vía Href en ProductCard (anchor real + stopPropagation en el botón Agregar) — cero ediciones en Storefront.razor.cs. 10 tests nuevos; 952/952. Desviaciones: ninguna sustantiva; currency fallback $ documentado.
