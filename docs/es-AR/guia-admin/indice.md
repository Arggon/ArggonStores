# Guía de administración de la plataforma

> Describe lo que el código hace hoy en `master`. English: [docs/en/admin-guide/README.md](../../en/admin-guide/README.md).

Esta guía es para quien opera ArggonStores como plataforma (no para el dueño de una tienda). Para el uso diario de una tienda, mirá la [guía de usuario](../guia-usuario/indice.md).

## 0. Modelo de la plataforma

- **Doble licencia:** el código es Open Source bajo **GNU AGPL-3.0** y existe una [Licencia Comercial](../../../COMMERCIAL-LICENSE.md) para marca blanca, forks cerrados y soporte SLA ([ADR-0017](../../adr/0017-open-source-free-merchant-model.md)).
- **Gratis para comercios:** en la nube oficial (`arggonstores.com`) las tiendas pagan **0 ARS/mes y 0% de comisión**; `Billing:SubscriptionsEnabled` queda en `false` para comercios. Los pagos con Mercado Pago van directo a la cuenta de cada tienda, sin custodia de fondos.
- **Dos modos de despliegue** ([ADR-0018](../../adr/0018-self-hosted-cloud-federation.md)): `Cloud` (marketplace + storefront) y `SelfHosted` (POS + storefront propio federado hacia la nube oficial). La configuración se expone en `GET /api/config/features`.

## 1. Administrador de plataforma (PlatformAdmin)

- Los roles del personal de una tienda siguen siendo dos: **Cashier** y **Manager** (`src/api/ArggonStores.Domain/Enums/UserRole.cs`). Los clientes de la tienda online usan la política `Customer`.
- **PlatformAdmin no es un rol de tienda: es una autenticación aparte** (esquema y política `PlatformAdmin` en `src/api/ArggonStores.Api/Auth/PlatformAdmin/`). La autorización se resuelve con un **grupo de seguridad de Microsoft Entra** emitido como claim `groups` por la app de administración; no hay usuarios ni contraseñas locales de plataforma ([runbook `platformadmin-entra.md`](../../runbooks/platformadmin-entra.md)).
- Las acciones sensibles exigen **step-up reciente** (política `RequireRecentStepUp`, 15 minutos, con `auth_time` / `amr` / `acrs`).
- **No hay pantallas `/admin` en la web.** Hoy la superficie de plataforma es solo API, bajo `api/platform-admin` (`src/api/ArggonStores.Api/Controllers/PlatformAdminController.cs`):

| Endpoint | Para qué |
|---|---|
| `GET /api/platform-admin/ping` | Comprobar que la autenticación de plataforma funciona. |
| `POST /api/platform-admin/step-up-check` | Verificar el step-up antes de una acción sensible. |
| `PUT /api/platform-admin/products/{id}` | Editar productos del catálogo maestro de la plataforma. |
| `POST /api/platform-admin/stores/{storeId}/operational-purge-authorizations` | Autorizar la depuración operativa de una tienda. |
| `GET …/billing/invoice-hooks/needs-receptor` · `POST …/requeue-with-date` · `POST …/close-not-invoiceable` | Operación de hooks de facturación B2B (detrás de `Billing:PlatformInvoiceOpsEnabled`). |

- La palabra `admin` sigue reservada como subdominio para que ninguna tienda la tome (`StoreSubdomain.cs`).

## 2. Alta de tiendas

- **El alta está cerrada por ahora.** Mientras el Acuerdo con el Comercio y su DPA sean borradores, el interruptor `MerchantAgreement:Published` (variable `MerchantAgreement__Published`) queda apagado, que es su valor por defecto. Entonces `POST /api/stores/register` rechaza toda alta con 400 `MerchantAgreement.SelfSignupClosed` y no escribe nada, y `POST /api/stores/{id}/agreement-acceptance` rechaza con 400 `MerchantAgreement.AcceptanceClosed`. Quién lo puede prender, la cadena de autorización y la verificación: [`docs/runbooks/merchant-agreement-published-gate.md`](../../runbooks/merchant-agreement-published-gate.md).
- **Cuando se abra, no hay aprobación.** Quien acepte el Acuerdo y el DPA registra una tienda desde la web con `POST /api/stores/register`, sin login (`StoresController.cs`). La tienda queda activa al crearse.
- El registro tiene límite de intentos: 10 cada 15 minutos (`RateLimiterPolicyExtensions.cs`).
- Las tiendas solo se crean con `/register`. `POST /api/stores` se eliminó, así que un Manager logueado no puede crear otras tiendas.
- **Instancias self-hosted:** no pasan por `/register`. Se registran desde su propio servidor con `POST /api/federation/register`, que valida la URL pública del storefront (anti-SSRF) y devuelve un `InstanceId` + `ApiKey`. El alta queda registrada en `FederatedStore` y se sincroniza con `PUT /api/federation/stores/{instanceId}/catalog` ([`SELF_HOSTING.md`](../../../SELF_HOSTING.md)).

## 3. Desactivar una tienda

- No hay suspensión desde la plataforma. Lo único que existe es `DELETE /api/stores/{id}`, que solo puede usar un **Manager de esa misma tienda** (`StoresController.cs`).
- No borra nada: marca la tienda como inactiva (`StoreService.cs`, `Store.cs`).
- Una tienda inactiva desaparece del marketplace (`MarketplaceSearchRepository.cs`) y su tienda online no se encuentra (`StorefrontController.cs`).
- No hay forma de reactivarla desde la app ni desde la API.
- **Borrado de datos:** la depuración operativa (retención) y el borrado de cuenta de comprador existen (`OperationalPurgeService`, `DELETE /api/account/me`); la plataforma solo **autoriza** depuraciones con `operational-purge-authorizations`.

## 4. Planes, cobros a tiendas y límites

- **Hoy no hay planes ni cobros a las tiendas.** El dominio de billing (`Application/Billing/`, `Infrastructure/Billing/`, planes por banda `B0`–`B4`, prueba de 3 meses, constancias) **existe en el código pero está apagado** con `Billing:SubscriptionsEnabled = false` (ADR-0017). Se conserva para facturación B2B a distribuidores y marcas.
- `GET /api/public/billing/plans` devuelve el catálogo con `SubscriptionsEnabled = false`, y la página `/marketplace/planes` muestra el modelo gratuito y Open Source.
- Los pagos con Mercado Pago van directo a la cuenta de cada tienda (guía de usuario, capítulo de Mercado Pago).

## 5. Catálogo de la plataforma

- Cada producto y categoría tiene dueño: una tienda (`Store`) o la plataforma (`Platform`) (`OwnerType.cs`).
- Las filas de la plataforma no las puede editar ni borrar ninguna tienda: la API responde 403 (`ProductService.cs`, `CategoryService.cs`).
- **Sí se pueden editar desde la plataforma** con `PUT /api/platform-admin/products/{id}` (autenticación PlatformAdmin + step-up). Las categorías de plataforma todavía solo se cambian con una migración o en la base.
- Las instancias self-hosted consumen el catálogo maestro con `GET /api/federation/catalog/master`.

## 6. Usuarios del personal

- No hay alta de cajeros ni de encargados desde la app (guía de usuario, capítulo 3, sección 9).
- Un usuario inactivo no puede entrar (`AuthController.cs`), pero no hay pantalla para desactivarlo.

TODO: alta, baja y cambio de rol del personal.

## 7. Pagos que no se acreditan (webhooks)

- Los webhooks fallidos de Mercado Pago se listan y se reencolan con `GET /api/webhooks/events/failed` y `POST /api/webhooks/events/{id}/requeue` (`WebhookEventsAdminController.cs`).
- Son **por tienda**: los usa el Manager de la tienda y solo ve sus propios eventos. Los eventos sin tienda no los ve nadie desde la API.
- La conciliación automática contra la API de Mercado Pago (`MercadoPagoOrderReconcileService`) está detrás de `Reconcile:Enabled`, apagada por defecto ([`mp-order-reconcile.md`](../../runbooks/mp-order-reconcile.md)).

TODO: cómo revisa la plataforma los eventos sin tienda.

## 8. Operación: deploy, migraciones y soporte

No se repiten acá. Seguí los runbooks:

- [Migraciones antes de un deploy a prod](../../runbooks/migrate-before-deploy.md)
- [Migración de propiedad del catálogo](../../runbooks/catalog-ownership-migration.md)
- [Backfill de números de pago](../../runbooks/backfill-payment-ids.md)
- [Playbook de soporte](../soporte/playbook-soporte.md)
- [Self-hosting federado](../../../SELF_HOSTING.md)

Todo cambio en prod necesita el OK explícito del dueño de la plataforma y un backup verificado, como dicen los runbooks.

## 9. Pendientes

TODO: suspensión/reactivación de tiendas desde la plataforma, revisión de altas nuevas, pantallas web para la administración de plataforma, y gestión del personal.
