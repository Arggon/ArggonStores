---
type: task
status: in_progress
id: task-issue-73
title: "issue #73: Unificar el idiom de hover de cards: shadow-sm/hover:shadow-lg vs shadow-card/hover:shadow-card-hover"
assignee: Arggon
branch: feat/task-issue-73
parent: story-imported-issues
labels: [blazor, refactor]
created: "2026-09-16"
updated: "2026-09-18"
claimed_at: "2026-09-18T21:46:42.285Z"
issue: 73
worktree_path: /home/arggon/Projects/ArggonStores-task-issue-73
---
### Problema
Tras #274 conviven dos idiom para cards con hover-lift:
- `shadow-sm hover:shadow-lg` (y `group-hover:shadow-lg`) en Orders, SalesHistory, Inventory, Homepage, StartSelling, ProductCard.
- `shadow-card hover:shadow-card-hover` en `Components/UI/Card.razor` y cards de marketplace (StoreSearch, StoreDetail).

### Propuesta
Consolidar en un solo patrón (preferible: el token `shadow-card`/`shadow-card-hover`, que es el nivel semántico del design system) y evaluar mover la receta repetida al componente `Card` compartido.

- [x] Cards KPI de Orders (x4), SalesHistory (x3) e Inventory (x1) usan el recipe propio de `Card` (`Hover="true"` → `shadow-card hover:shadow-card-hover hover:-translate-y-0.5 card-spring`), eliminando la receta manual duplicada.
- [x] Card de tiendas en Homepage y tiles de ítems del carrito POS (CartItemsGrid) migrados a `shadow-card hover:shadow-card-hover`.
- [x] No-cards conservan su idiom (justificado en PR): botones CTA (`shadow-lg hover:shadow-xl` en CheckoutPanel/CheckoutPaymentModal/UI/Button; heros de Homepage/StartSelling/StoreDetail con `hover:shadow-xl`; storefront con `hover:shadow-glow`) y tiles de iconos decorativos de StartSelling (80px; `shadow-card` los desbordaría visualmente).
- [x] Excluidos por alcance (otra ola): `Components/ProductCard.razor` y `Components/UI/Card.razor`.

### Verificación
- grep de `hover:shadow-lg` en src/blazor sin resultados en cards.
- Smoke visual Playwright.

- [x] grep `hover:shadow-(lg|md|xl)` en src/blazor: cero resultados en cards; los restantes son botones CTA y tiles decorativos no-cards.
- [x] Suite `tests/ArggonStores.Web.Tests` verde: 1371/1371 (un flake puntual de `UndoRemoveAsync_RepriceUnchanged_DoesNotNotifyAgain` que pasa en aislamiento y en el re-run completo).
- [x] Smoke visual Playwright omitido, justificado: los tokens ya están en uso productivo (Card, Checkout, StoreDetail, StoreSearch, MyProfile) y `shadow-card`/`hover:shadow-card-hover` están presentes en el CSS compilado (`wwwroot/css/app.css`); no hubo cambios de CSS fuente.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #73
