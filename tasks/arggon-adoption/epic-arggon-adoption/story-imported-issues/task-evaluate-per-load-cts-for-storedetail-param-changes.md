---
type: task
status: in_progress
id: task-evaluate-per-load-cts-for-storedetail-param-changes
title: Evaluate per-load CTS for StoreDetail param changes
assignee: Arggon
branch: feat/task-evaluate-per-load-cts-for-storedetail-param-changes
parent: story-imported-issues
labels: [blazor, reliability]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T12:50:26.655Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-evaluate-per-load-cts-for-storedetail-param-changes
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-evaluate-per-load-cts-for-storedetail-param-changes.md
  Leaves live only under a story. id is the filename stem: task-evaluate-per-load-cts-for-storedetail-param-changes.
  CLI `arggon create task evaluate-per-load-cts-for-storedetail-param-changes` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Evaluate per-load CTS for StoreDetail param changes

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] **Alcanzabilidad analizada con evidencia**: no existe ninguna navegación in-product hacia `/marketplace/stores/{subdomain}/detail` — cero `<a href>` y cero `NavigateTo` a esa ruta en `src/blazor/ArggonStores.Web`; todos los enlaces de tiendas apuntan a la ruta del Storefront (detalle completo en Notes, comentario de cierre).
- [x] **Decisión: NO implementar CTS por-load en StoreDetail.** Además de inalcanzable, la carrera "respuesta vieja resuelve después de la nueva" es estructuralmente imposible: el único disparador del fetch es `OnParametersSetAsync` y Blazor serializa `SetParametersAsync` por instancia, por lo que un load nuevo nunca arranca mientras el anterior está en vuelo (un CTS por-load jamás tendría nada que cancelar).
- [x] **Carrera de dispose ya cubierta**: el CTS ligado a disposal + catch de `OperationCanceledException` del fix issue-55 se mantiene; `StoreDetailCancellationTest` en verde.
- [x] `dotnet build` (raíz) y `dotnet test tests/ArggonStores.Web.Tests` en verde; sin cambios de código en `src/` ni `tests/` (decisión documental).

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #128 (bug-issue-55). El fetch de StoreDetail vive en OnParametersSetAsync: puede re-correr en navegaciones SPA con subdominio nuevo. El token ligado a disposal cubre la carrera de dispose, pero no la re-entrancia por cambio de parámetros (respuesta vieja puede resolver después de la nueva). Evaluar CTS por-load linkeado al disposal (como productsCts de Storefront) si ese escenario es real; descartar con justificación si no.

### 2026-09-17 @Arggon
Cierre del análisis: NO se implementa CTS por-load. Evidencia:

1. Alcanzabilidad (grep exhaustivo en src/blazor/ArggonStores.Web): no existe ningún <a href> ni NavigationManager.NavigateTo hacia /marketplace/stores/{subdomain}/detail. Todos los enlaces de tiendas apuntan a la ruta del Storefront: StoreSearch.razor:86,182; Homepage.razor:99; ManagerLayout.razor:28; y el propio StoreDetail.razor:119 ('Explorar Productos'). AppRoutes.MarketplaceStoreDetail(subdomain), pese al nombre, resuelve a la ruta del Storefront (AppRoutes.cs:35-36; consumidores: Storefront.razor.cs y CreateStore.razor). Las tarjetas de producto navegan a /product/{Id}?store= (Storefront.razor:128). Único acceso a la página: URL directa/bookmark → carga completa del documento → instancia nueva → el [Parameter] Subdomain nunca cambia sin dispose.

2. Imposibilidad estructural (aplica incluso si en el futuro aparece un enlace cross-store en esta misma ruta): el único disparador del fetch es OnParametersSetAsync (sin event handlers, sin debounce, sin suscripción a LocationChanged). Blazor serializa el ciclo por instancia: el renderer solo aplica el render de la nueva navegación cuando el SetParametersAsync pendiente completa, de modo que un load NUEVO no puede arrancar mientras el VIEJO está en vuelo. La interleaving 'respuesta vieja resuelve después de la nueva' no puede ocurrir; el estado final siempre es el del subdominio nuevo.

3. Consistencia con el patrón hermano: Storefront obtiene la store UNA vez por visita con disposeCts.Token únicamente (LoadStore, 'fetched exactly once per visit'); el productsCts por-load + requestId guard existe porque LoadProducts sí tiene disparadores concurrentes reales (búsqueda con debounce, paginación, LocationChanged de query). En StoreDetail un CTS por-load nunca cancelaría ninguna petición: cuando el siguiente load arranca, el anterior ya terminó — sería código muerto.

4. La única carrera real de StoreDetail (dispose en vuelo) ya está cubierta por el CTS ligado a disposal + catch de OperationCanceledException del fix issue-55; StoreDetailCancellationTest sigue en verde.

Residuos fuera de alcance: (a) render transitorio de datos viejos bajo URL nueva solo existiría con navegación same-route cross-store (hoy inexistente; la mitigación correcta sería cancelar en LocationChanged, no un CTS por-load); (b) spec-ui-page-redesign-137 contempla una futura sección 'related stores' en StoreDetail — si esa feature enlaza stores en esta ruta, re-evaluar en su propio ítem. Verificación: dotnet build (raíz) ok; dotnet test tests/ArggonStores.Web.Tests → 1066/1066 pasando; sin cambios de código.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED - decision documentada con rigor. Hallazgo: el escenario NO es alcanzable (grep exhaustivo: cero links/NavigateTo a la ruta de StoreDetail; solo entrada por URL directa = dispose; AppRoutes.MarketplaceStoreDetail es un naming enganoso que apunta al storefront). Ademas la carrera es estructuralmente imposible: OnParametersSetAsync es el unico trigger y Blazor serializa SetParametersAsync por instancia. Tracker-only (sin codigo). Follow-up archivado: rename del helper de rutas; re-evaluar si spec-ui-page-redesign-137 agrega related stores en StoreDetail.
