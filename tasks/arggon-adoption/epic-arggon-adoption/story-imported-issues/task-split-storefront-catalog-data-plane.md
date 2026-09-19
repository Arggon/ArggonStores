---
type: task
status: in_progress
id: task-split-storefront-catalog-data-plane
title: "Split del data-plane de StorefrontCatalog (807 lineas) + presupuestos de pagina restantes (Storefront 344/150, Inventory 475/300)"
assignee: Arggon
branch: feat/task-split-storefront-catalog-data-plane
parent: story-imported-issues
labels: [architectural-debt, blazor]
created: "2026-09-19"
updated: "2026-09-19"
claimed_at: "2026-09-19T19:59:23.893Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-split-storefront-catalog-data-plane
---


<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-split-storefront-catalog-data-plane.md
  Leaves live only under a story. id is the filename stem: task-split-storefront-catalog-data-plane.
  CLI `arggon create task split-storefront-catalog-data-plane` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Split del data-plane de StorefrontCatalog (807 lineas) + presupuestos de pagina restantes (Storefront 344/150, Inventory 475/300)

## Context

<!-- Why this task exists. -->

Tras el decompose del Storefront (PR #475), `StorefrontCatalog.razor.cs` quedo en 807 lineas concentrando el data-plane del catalogo (carga de productos/categorias/store, paginacion con URL-sync, busqueda/debounce, filtros, guards de staleness) junto con la logica de vista. Los presupuestos de spec-inventory-component-decomposition-056 siguen excedidos en las paginas (Storefront 344/150, Inventory 475/300).

## Acceptance

- [x] Data-plane del catalogo extraido a clase dedicada `Components/Storefront/StorefrontCatalogDataPlane.cs` (nueva, 497 lineas): carga store/categorias/productos, `?page` URL-sync (ReadPageFromUri/SyncPageToUrl/LocationChanged), busqueda/debounce (`SearchDebounceScheduler` + seam `SearchDebounceTaskForTests`), filtros de categoria, guards de staleness (request-ids + CTSs + disposeCts) y reload por cambio de subdominio (`ResetForFreshVisit` + `ReloadCatalogForSubdomain`). `StorefrontCatalog.razor.cs`: 807 → 396 lineas (plano de vista).
- [x] Patron fiel al repo: helper owned por el componente (patron `SearchDebounceScheduler`), NO servicio DI — el lifetime debe cascadar con el Dispose del componente (pinned por `DebouncedSearch_DisposedMidDebounce_NoFetchAfterDispose`); el parametro `Subdomain` vivo se observa via closure para que las checks de supersesion vean updates a mitad de carga igual que antes. Decision y razonamiento documentados en el class doc del data-plane.
- [x] Extracciones accesorias fieles: toast host → child `StorefrontToastHost` (marca y semantica @key identicas, `data-testid='toast-host'` preservado); sweep de order tokens → `OrderTokenStorage.SweepStaleOrderTokensAsync` (la clase que ya poseia el contrato del envelope).
- [x] Inventory 475 → 315 (meta 300): `Components/Inventory/InventoryDataPlane.cs` (nueva, 286) con carga products+merge de store-inventory, categorias, busqueda/debounce, paginacion, guards, mutaciones in-place de stock/precio (`UpdateProduct`); la pagina queda con orquestacion de modals, toast y glue de boot. Seam y Dispose del pagina delegan al data-plane (`InventoryPageTest` intacto).
- [x] Presupuesto Storefront 344/150: evaluado y documentado como residual por ADR-0001 regla 3 — el split del data-plane no mueve lineas de la pagina (nunca tuvo data-plane del catalogo); su cuerpo es el bloque payment-return/orphan-orderId/order-token/init_point-validation que la propia spec asigna al orquestador; recortarlo implica extraer una clase de flujo de pago (re-arquitectura no hecha aca). Residuales actualizados en la nota de la spec 056 (Storefront 344/150, Catalog 396/~300 vista, Inventory 315/300).
- [x] SIN cambios de comportamiento observable: cero cambios en `tests/` (los tests son el contrato) — suite Web completa verde 2 corridas: 1410/1410 y 1410/1410; storefront 318/318, inventory 53/53; `arggon validate` ok.
- [x] Smoke Playwright (stack propio desde este worktree, anonimo en storefront; admin seed para inventory; stack bajado al terminar): desktop — catalogo renderiza (Tienda Principal, 24 cards, 12 chips), busqueda "milk" → 6 resultados, paginacion Next → URL `?page=2` + pager "pagina 2 de 3", back del browser → pagina 1 sin `?page` (LocationChanged), Agregar → toast "Producto agregado al carrito" (StorefrontToastHost) + linea en carrito, "Finalizar Compra" → formulario checkout revelado (Total $3.55); mobile 360px — catalogo + busqueda "yogurt" → 3 resultados + toast; inventory desktop y mobile — KPI "Total de Productos 52", grilla 20 filas, pager "pagina 1 de 3", busqueda "milk" → 6 filas + KPI 6.
- [x] Nota residual en `docs/specs/spec-inventory-component-decomposition-056.md` (mismo mecanismo ADR-0001 regla 3 ya usado por el item anterior) + commits conventional incrementales (refactor(web) x2, docs(specs)).

## Notes

### 2026-09-19 @Arggon
Implementado en feat/task-split-storefront-catalog-data-plane (worktree exclusivo).

MAPA DEL SPLIT (lineas antes → despues):
- StorefrontCatalog.razor.cs: 807 → 396 (plano de vista: injects/params/eventos, flujo add-to-cart + weight modal, session→cart, checkout reveal, boot orchestration).
- StorefrontCatalogDataPlane.cs: NUEVA 497 (plano de datos: LoadStore/LoadCategories/LoadProducts con request-id guards verbatim, URL-sync, debounce, filtros, ResetForFreshVisit/ReloadCatalogForSubdomain).
- StorefrontToastHost.razor(+.cs): NUEVO 15+55 (host del toast, markup identico).
- OrderTokenStorage.cs: 64 → 115 (+SweepStaleOrderTokensAsync movido del catalogo, misma semantica de catches/logging).
- StorefrontCatalog.razor: 176 → 165 (solo re-referencias a DataPlane.* + host child).
- Inventory.razor.cs: 475 → 315; InventoryDataPlane.cs NUEVA 286; Inventory.razor 150 (re-referencias).
- Storefront.razor(+.cs): 344 combinadas, SIN cambios (residual documentado).

BOUNDARIES: los planos naturales del catalogo segun el item son carga/datos + URL-sync + guards (→ data-plane) vs interaccion/estado de UI (→ queda en el componente). El data-plane recibe colaboradores por ctor (servicios, TimeProvider, subdomain via Func<string> para observar el parametro vivo, StateHasChanged/InvokeAsync delegados, storeLoaded→OnStoreLoaded) — mismo estilo SearchDebounceScheduler; no es servicio DI a proposito: el unit de estado por-visita es la instancia del componente y el Dispose debe cascadar (test de dispose-mid-debounce). ShowToast de Inventory pasa como delegado porque el catch de LoadProducts levanta toast (comportamiento preservado).

DESVIOS/NOTAS: (1) el objetivo "bajo o cerca de 300" para el code-behind del catalogo quedo en 396: el residual es plano de vista intransferible (weight/cart-add flow necesita CartState+ToastService del componente; session-glue idem) — forzarlo significaria micro-componentes sin sentido; documentado en la spec. (2) El smoke inicial compartia la sesion "default" de playwright-cli con un agente hermano (puerto 8085) — detectado por un DOM ajeno; se repitio todo en sesiones con nombre (`-s=split-catalog-*`) aisladas; los gates previos (render/busqueda) ya habian corrido contra mi build en 8090 y se re-verificaron. (3) El stack propio corrijo fuera del AppHost (puertos 5000/8080 ocupados por el stack del hermano): Postgres propio en 5434 (contenedor efimero, eliminado), API :5010 (con Antiforgery__CookieSecurePolicy=None como inyecta el AppHost en dev), Blazor devserver :8090 (ApiBaseUrl temporal en wwwroot/appsettings.Development.json, REVERTIDO — arbol limpio).

PR a continuation; no se toco nada fuera de alcance (src/blazor Web + docs/specs/056 + md del item; tests/ intacto).

### 2026-09-19 @Arggon
Implementado en feat/task-split-storefront-catalog-data-plane. Split: StorefrontCatalog.razor.cs 807 -> 396 (vista) + StorefrontCatalogDataPlane.cs NUEVA 497 (carga store/categorias/productos, URL-sync ?page, debounce, filtros, guards de staleness, reload por subdominio); patron helper owned por el componente (estilo SearchDebounceScheduler, NO DI: lifetime cascadado con Dispose del componente, Subdomain vivo via closure). Accesorios: toast host -> StorefrontToastHost child; sweep de order tokens -> OrderTokenStorage. Inventory 475 -> 315 + InventoryDataPlane NUEVA 286 (merge products+store-inventory, debounce, paginacion, guards, UpdateProduct stock/precio); pagina queda orquestacion de modals/toast/boot. Storefront 344/150 SIN cambios: residual documentado por ADR-0001 regla 3 en spec 056 (el cuerpo de la pagina es el bloque payment-return/order-token/init_point que la spec asigna al orquestador; recortarlo es re-arquitectura no hecha aca). Residuales: Catalog 396/~300 (residual = plano de vista), Inventory 315/300 (residual = orquestacion de modals). GATES: tests/ INTACTO (contrato); suite Web 1410/1410 x2 corridas; storefront 318, inventory 53; arggon validate ok; smoke Playwright en stack propio (pg 5434 efimero, API 5010, web 8090; bajado): storefront desktop/mobile catalogo+busqueda+paginacion(?page=2+back)+carrito+toast(host nuevo)+reveal checkout, inventory desktop/mobile KPI 52 + grilla 20 + pager + busqueda. Nota: sesion default de playwright-cli compartida con agente hermano detectada y aislada con sesiones con nombre.

### 2026-09-19 @Arggon
Review verdict (coordinator): APPROVED. PR #477 — data-plane como helper owned por el componente (decision correcta vs DI: el unit de estado por-visita ES la instancia y el Dispose cascada); guards con Subdomain como Func<string> preservando supersession a mitad de carga; orden verbatim del reload por subdominio; presupuestos catalog 807→396 e inventory 475→315 con residuales documentados. Verificacion independiente del coordinator: 24 cards, milk→6, page=2, toast del nuevo host visible, reveal 139px enfocado. Mergeado en dev. (Nota: shim de mise roto — CLI restaurado via wrapper ~/.local/bin/arggon)
