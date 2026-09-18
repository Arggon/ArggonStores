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
