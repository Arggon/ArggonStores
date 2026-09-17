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
