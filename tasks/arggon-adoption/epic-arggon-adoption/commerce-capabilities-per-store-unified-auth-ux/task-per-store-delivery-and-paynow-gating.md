---
type: task
status: in_progress
id: task-per-store-delivery-and-paynow-gating
title: Per-store delivery toggle (admin panel) + storefront gating of pay-now when MercadoPago is disabled (reqs 1+2)
assignee: Arggon
branch: feat/task-per-store-delivery-and-paynow-gating
parent: commerce-capabilities-per-store-unified-auth-ux
labels: [ecommerce, api, blazor]
created: "2026-09-19"
updated: "2026-09-19"
claimed_at: "2026-09-19T20:03:36.071Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-per-store-delivery-and-paynow-gating
---


<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/commerce-capabilities-per-store-unified-auth-ux/task-per-store-delivery-and-paynow-gating.md
  Leaves live only under a story. id is the filename stem: task-per-store-delivery-and-paynow-gating.
  CLI `arggon create task per-store-delivery-and-paynow-gating` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Per-store delivery toggle (admin panel) + storefront gating of pay-now when MercadoPago is disabled (reqs 1+2)

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-19 @Arggon
Exploración completa. Mapa del patrón MP per-store (entidad→migración→API→admin→público→storefront):

1. ENTIDAD: Domain/Entities/StoreSettings.cs — 1:1 con Store (StoreId único), bool? MercadoPagoEnabled + credenciales encriptadas, mutador UpdateMercadoPagoCredentials con UpdatedAt. Migración 20260824223355_AddPerStoreMercadoPagoCredentials.
2. APPLICATION: StoreSettingsService — GetOrEnsureAsync (idempotente, resuelve unique-violation), UpdateAsync con apply parcial (null/valor enmascarado = sin cambio). DTOs compartidos en Shared/Store/StoreSettings.cs (StoreSettingsDto con estado enmascarado, UpdateStoreSettingsRequest con null=sin cambio).
3. API: StoresController GET/PUT /api/stores/{id}/settings ([Authorize(Roles="Manager")] + RequireStore).
4. RUNTIME GATING: StoreMercadoPagoResolver.ResolveAsync → null cuando MercadoPagoEnabled!=true o sin token → MercadoPagoGateway lanza → payment-preference responde 400 genérico. Es decir: el gating server-side de MP ya queda cubierto por el resolver apenas exista el toggle.
5. ADMIN UI: Pages/StoreSettings.razor — switch (role=switch, aria-checked) + Guardar via UpdateStoreSettingsRequest.
6. PÚBLICO: hoy PublicStoreDto NO expone flags; mapper PublicStoreMapper.ToPublicStoreDto(StoreDto, PosSettings); GET /api/public/stores/{subdomain} con output-cache 60s.

Checkout actual: StorefrontCheckout (llega a StorefrontCartAside como RenderFragment desde StorefrontCatalog) tiene fulfillment Delivery/Pickup hardcodeado y SubmitOrder llama SIEMPRE CreatePaymentPreferenceAsync (InitPoint o PreferenceError). La confirmación (StorefrontOrderConfirmation) muestra 'Pagar Ahora' cuando PaymentStatus==pending y YA recibe PublicStoreDto como parámetro. CreateOrder server-side no valida fulfillment contra capacidades del store.

Decisiones: (a) StoreSettings.DeliveryEnabled bool NOT NULL default true — delivery funciona hoy en todas las tiendas, el toggle sólo apaga; (b) request bool? null=sin cambio, espejo MP; (c) nueva lectura read-only IStoreSettingsService.GetAsync (GetOrEnsure escribe, no sirve para paths públicos); (d) PublicStoreDto gana DeliveryEnabled+MercadoPagoEnabled con default true (fail-open para caché/WASM viejo; el server sigue fail-closed); (e) gating server-side de Delivery en StorefrontController.CreateOrder → 400; (f) StorefrontCheckout se auto-abastece vía IMarketplaceClientService.GetPublicStoreAsync (cacheado) — no toca StorefrontCatalog ni Pages/Storefront (zona congelada por refactor paralelo); la confirmación gates el botón con su parámetro Store existente. Spec a crear: spec-store-commerce-capabilities.
