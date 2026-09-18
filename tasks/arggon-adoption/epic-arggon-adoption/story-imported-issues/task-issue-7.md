---
type: task
status: in_progress
id: task-issue-7
title: "issue #7: Web: Storefront asume un subdominio por instancia — estado (incl. storeNotFound) queda stale en navegación SPA entre tiendas"
assignee: Arggon
branch: feat/task-issue-7
parent: story-imported-issues
labels: [blazor, priority-low, ux, architectural-debt]
created: "2026-09-16"
updated: "2026-09-18"
claimed_at: "2026-09-18T17:22:03.597Z"
issue: 7
worktree_path: /home/arggon/Projects/ArggonStores-task-issue-7
---
Follow-up del review de #305 (PR #421).

## Problema

`Storefront` sirve dos rutas (`/storefront/{subdomain}` y `/marketplace/stores/{subdomain}`) y Blazor reutiliza la instancia del componente en navegaciones same-template. La página entera (store branding, products, categories, `CartState.SetSubdomain`, y ahora también `storeNotFound`) inicializa solo en `OnInitializedAsync` y `OnParametersSetAsync` hace early-return, así que:

- cambiar de subdominio sin pasar por marketplace deja datos de la tienda anterior
- `storeNotFound` (agregado en #305) nunca se resetea: una navegación hipotética a una tienda válida seguiría mostrando "Tienda no encontrada"

Hoy es inalcanzable en la práctica (no hay links cruzados entre tiendas dentro de la página; las rutas reales pasan por marketplace → nueva instancia), pero el invariante se mantiene solo por convención.

## Propuesta

- [x] Detectar cambio de `Subdomain` en `OnParametersSetAsync` y recargar estado (o forzar instancia nueva por ruta+parámetro) — decisión: detección + recarga; forzar instancia nueva no es viable para `@page` (el Router las renderiza directo, sin seam de `@key` por parámetro). El marcador se asigna al inicio de `OnInitializedAsync` para que los parameter-sets re-entrantes del clamp de deep-link no disparen recarga espuria
- [x] Reset explícito de `storeNotFound` en el reload (y todo el estado por-tienda: branding, productos, categorías, chips, search/page, modal, checkout, payment-return; carrito vía `SetSubdomain` + `InitializeAsync`; in-flight se cancela con el patrón CTS existente + guards de request-id en store/categories)
- [x] bUnit: navegación same-component A → B renderiza datos de B (`StorefrontSubdomainChangeTest`: A→B con datos de B, no-encontrada→válida sin "Tienda no encontrada", reset de search, y payment-return same-subdomain intacto)

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #7

### 2026-09-18 @Arggon
Implementado en feat/task-issue-7 (worktree limpio tras los cortes: re-hecho desde cero, commits incrementales).

Decision de diseño: detección de cambio de Subdomain en OnParametersSetAsync (comparando contra un marcador loadedSubdomain) + recarga equivalente a la visita inicial; descartada la alternativa de forzar instancia nueva por ruta+parametro (los componentes @page los renderiza el Router directo, no hay seam de @key por parametro de ruta). El marcador se asigna AL INICIO de OnInitializedAsync: el clamp de deep-links (?page=99 → SyncPageToUrl → NavigateTo) puede re-entrar OnParametersSetAsync durante la carga inicial, y con el marcador vacio disparaba una recarga espuria (regresion detectada por DeepLink_BeyondLastPage_ClampsToLastPage_WithoutLoop, corregida).

La detección corre ANTES del early-return de payment-return (OrderIdQuery null), que sino saltaba todo el parameter-set; ante cambio de subdominio la recarga completa primero y luego se procesa un par de retorno fresco — equivalente a un full-page load de la misma URL. Same-subdomain (retornos, ?page, re-binds) nunca recarga.

Reset explicito en el reload: storeNotFound, store/branding, productos, categorias, chips, searchTerm/selectedCategoryId/currentPage (pagina releida de la URL nueva, semantica deep-link), totalPages, anuncios, modal de peso, checkout form, orderConfirmation/paymentPreferenceUrl/checkoutError, paymentReturnOrderId/Status, returningFromPayment, processedReturn; carrito via SetSubdomain + InitializeAsync (contrato documentado de re-inicializacion por tenant). In-flight: debounce de search cancelado; productos reusa CTS + request-id; se agrego request-id guard a LoadStore/LoadCategories para que respuestas stale de la tienda anterior no pisen el estado nuevo; checks de supersession tras cada await para recargas A→B→C entrelazadas.

Tests nuevos (StorefrontSubdomainChangeTest, 4): A→B same-component renderiza datos de B (branding/chips/productos, carrito re-bound, query en defaults de visita nueva); no-encontrada (404 result contract) → valida NO muestra 'Tienda no encontrada'; reset de searchTerm; payment-return same-subdomain sigue procesando exactamente una vez.

Suite Web completa: 1362/1362 verde (StorefrontPaymentReturnTest, StorefrontPaginationTest, StorefrontNotFoundStateTest, StorefrontPageTest incluidos). PR a continuacion.

### 2026-09-18 @Arggon
Review verdict (coordinator): APPROVED. PR #443 — detección en OnParametersSetAsync con ordenamiento correcto vs payment-return (documentado); marcador asignado pre-await en init (evita recarga espuria del clamp de deep-links, regresión cazada por la suite); reset exhaustivo incluido storeNotFound; guards request-id nuevos en LoadStore/LoadCategories + supersession tras cada await (A→B→C); carrito via SetSubdomain+InitializeAsync con contrato documentado; 4 tests nuevos de cambio de tienda. Suite 1362/1362. Mergeado en dev. Issue GH #424 cerrado.
