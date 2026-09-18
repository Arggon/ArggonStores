---
type: task
status: done
id: task-issue-73
title: "issue #73: Unificar el idiom de hover de cards: shadow-sm/hover:shadow-lg vs shadow-card/hover:shadow-card-hover"
assignee: Arggon
branch: feat/task-issue-73
parent: story-imported-issues
labels: [blazor, refactor]
created: "2026-09-16"
updated: "2026-09-18"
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

### 2026-09-18 @Arggon
Unificacion de idiom de hover de cards completada (branch feat/task-issue-73, PR a dev).

MIGRADOS al token shadow-card/hover:shadow-card-hover:
- Orders.razor (x4 KPI cards), SalesHistory.razor (x3), Inventory.razor (x1): ahora usan el recipe del componente Card (Hover=true -> shadow-card hover:shadow-card-hover hover:-translate-y-0.5 card-spring), eliminando la receta manual duplicada (paso 3 del md: resuelto sin rediseño, el componente ya existia).
- Homepage.razor card de tiendas: swap directo shadow-md/hover:shadow-lg -> tokens (se conserva lift -translate-y-1 y card-spring).
- CartItemsGrid.razor tiles del carrito POS: shadow-sm/hover:shadow-md -> tokens.

FUERA (no-cards, con justificacion):
- Botones CTA gradiente shadow-lg hover:shadow-xl (CheckoutPanel, CheckoutPaymentModal x3, UI/Button variant gradient) y heros con hover:shadow-xl (Homepage, StartSelling x2, StoreDetail) y hover:shadow-glow (StorefrontCartAside/Checkout/WeightModal): idiom de botones, no cards.
- StartSelling.razor x4 tiles de iconos 80px (shadow-md group-hover:shadow-lg): decorativos, shadow-card (0 20px 40px) los desbordaria visualmente.
- Sombras estaticas sin hover (tablas contenedores, empty states, shadow-card-soft de Dashboard): otro eje, follow-up si se quiere.
- EXCLUIDOS por alcance: ProductCard.razor y UI/Card.razor (otra ola).

MATICES senalados en el PR (no forzados): hover:shadow-card-hover (0 24px 60px, 12%) es mas intenso que el viejo hover:shadow-lg (0 16px 40px, 10%) y claramente mas que hover:shadow-md del tile de carrito; y las KPI cards ahora descansan en shadow-card (6% suave) en vez de shadow-sm, igual que el resto de las cards Card-based en produccion. Las filas mobile de SalesHistory/Orders no usan sombra en hover (solo bg), no habia nada que migrar ahi.

VERIFICACION: grep hover:shadow-(lg|md|xl) en src/blazor sin resultados en cards. Suite tests/ArggonStores.Web.Tests 1371/1371 verde (un flake puntual de StorefrontCartStateTest.UndoRemoveAsync_RepriceUnchanged_DoesNotNotifyAgain, pasa en aislamiento y en re-run). Smoke Playwright omitido: tokens ya en uso productivo (Card/Checkout/StoreDetail/StoreSearch/MyProfile) y utilidades presentes en CSS compilado; no hubo cambios de CSS fuente (no hizo falta npm run build:css).

### 2026-09-18 @Arggon
Review verdict (coordinator): APPROVED. PR #445 — las 9 cards ya usaban Card con Hover=false + receta manual; migrar a Hover=true delega en la receta canónica y elimina la duplicación (el paso 'receta al componente' del md resuelto donde era directo); exclusiones justificadas (CTA/heros/tiles, intensidad canonical documentada); UI/Card.razor intacto (exclusión de ola respetada); grep sin hover-shadow en cards; suite 1371/1371. Datapoint: UndoRemoveAsync falló 1 vez en corrida completa y pasó aislado+re-run — el watchlist de flake de task-issue-26 ya lo documenta. Mergeado en dev. Issue GH #324 cerrado.

### 2026-09-18 @Arggon
Smoke retroactivo (coordinator, browser real — ADR 0008): OK. Stack dev post-merge, login admin, 3 pantallas: orders=4 shadow-card, inventory=2, sales-history=3 (desktop 1280 Y mobile 390, con 10 filas de datos), hover-legacy=0 en todas; cero errores de consola relevantes (solo el probe anónimo 401 pre-login, normal). Screenshots en /tmp/smoke-445/. Nota operativa: el rate limit del LoginPolicy bloqueó sesiones de smoke repetidas (retryAfter 900s) — comportamiento correcto de #365/#422; para smokes encadenados, reiniciar el stack o esperar la ventana.
