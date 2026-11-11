# Guía de administración de la plataforma (borrador)

> Basado en el código de `dev` (7e1d8b83). Describe solo lo que el código hace hoy. Lo marcado **TODO** falta definirlo o construirlo (#901). English: [docs/en/admin-guide/README.md](../../en/admin-guide/README.md).

Esta guía es para quien opera ArggonStores como plataforma (no para el dueño de una tienda). Para el uso diario de una tienda, mirá la [guía de usuario](../guia-usuario/indice.md).

## 1. Hoy no existe un rol de administrador de plataforma

Tené esto claro antes de seguir: **el código no tiene un rol PlatformAdmin**.

- Los roles de personal son solo dos: **Cashier** y **Manager** (`src/api/ArggonStores.Domain/Enums/UserRole.cs:3-7`). Los clientes de la tienda online usan la política `Customer` (`AccountController.cs:138`).
- Todo endpoint de gestión pide `Manager` y, en general, `[RequireStore]`: actúa solo sobre la tienda del usuario logueado (por ejemplo `StoresController.cs:312-314`).
- No hay pantallas `/admin` ni endpoints de plataforma. La palabra `admin` está reservada como subdominio para que ninguna tienda la tome (`StoreSubdomain.cs:26`).

TODO (#729, Gonzalo): definir el rol de administrador de plataforma, quién lo tiene y qué puede hacer.

## 2. Alta de tiendas

- **El alta está cerrada por ahora.** Mientras el Acuerdo con el Comercio y su DPA sean borradores, el interruptor `MerchantAgreement:Published` (variable `MerchantAgreement__Published`) queda apagado, que es su valor por defecto. Entonces `POST /api/stores/register` rechaza toda alta con 400 `MerchantAgreement.SelfSignupClosed` y no escribe nada, y `POST /api/stores/{id}/agreement-acceptance` rechaza con 400 `MerchantAgreement.AcceptanceClosed`. Quién lo puede prender, la cadena de autorización y la verificación: [`docs/runbooks/merchant-agreement-published-gate.md`](../../runbooks/merchant-agreement-published-gate.md).
- **Cuando se abra, no hay aprobación.** Quien acepte el Acuerdo y el DPA registra una tienda desde la web con `POST /api/stores/register`, sin login (`StoresController.cs:443-461`). La tienda queda activa al crearse (`Store.cs:38`).
- El registro tiene límite de intentos: 10 cada 15 minutos (`RateLimiterPolicyExtensions.cs:56-57`).
- Las tiendas solo se crean con `/register`. `POST /api/stores` se eliminó (#931), así que un Manager logueado no puede crear otras tiendas.
- El paso a paso para el dueño está en la guía de usuario (capítulo 1 y la guía de alta de tienda).

TODO (Gonzalo): ¿hace falta revisar o aprobar tiendas nuevas antes de que vendan?

## 3. Desactivar una tienda

- No hay suspensión desde la plataforma. Lo único que existe es `DELETE /api/stores/{id}`, que solo puede usar un **Manager de esa misma tienda** (`StoresController.cs:327-337`).
- No borra nada: marca la tienda como inactiva (`StoreService.cs:303-313`, `Store.cs:186-190`).
- Una tienda inactiva desaparece del marketplace (`MarketplaceSearchRepository.cs:39`) y su tienda online no se encuentra (`StorefrontController.cs:280`).
- No hay forma de reactivarla desde la app ni desde la API.

TODO: suspender o reactivar una tienda desde la plataforma, y qué pasa con sus pedidos abiertos y su turno de caja.

## 4. Planes, cobros a tiendas y límites

No hay planes, suscripciones ni cobros a las tiendas en el código. Los pagos con Mercado Pago van directo a la cuenta de cada tienda (guía de usuario, capítulo de Mercado Pago).

TODO (Gonzalo): modelo comercial (planes, prueba gratis, comisiones).

## 5. Catálogo de la plataforma

- Cada producto y categoría tiene dueño: una tienda (`Store`) o la plataforma (`Platform`) (`OwnerType.cs:13-23`).
- Las filas de la plataforma no las puede editar ni borrar ninguna tienda: la API responde 403 (`ProductService.cs:343-355`, `CategoryService.cs:92-95`).
- Tampoco las puede editar nadie más desde la app: hoy solo se cambian con una migración o en la base.

TODO (#729): gestión del catálogo de la plataforma cuando exista el rol.

## 6. Usuarios del personal

- No hay alta de cajeros ni de encargados desde la app (guía de usuario, capítulo 3, sección 9).
- Un usuario inactivo no puede entrar (`AuthController.cs:65`), pero no hay pantalla para desactivarlo.

TODO: alta, baja y cambio de rol del personal.

## 7. Pagos que no se acreditan (webhooks)

- Los webhooks fallidos de Mercado Pago se listan y se reencolan con `GET /api/webhooks/events/failed` y `POST /api/webhooks/events/{id}/requeue` (`WebhookEventsAdminController.cs:10-80`).
- Son **por tienda**: los usa el Manager de la tienda y solo ve sus propios eventos (#730). Los eventos sin tienda no los ve nadie desde la API.

TODO: cómo revisa la plataforma los eventos sin tienda.

## 8. Operación: deploy, migraciones y soporte

No se repiten acá. Seguí los runbooks:

- [Migraciones antes de un deploy a prod](../../runbooks/migrate-before-deploy.md) (#734, #820)
- [Migración de propiedad del catálogo](../../runbooks/catalog-ownership-migration.md) (#729)
- [Backfill de números de pago](../../runbooks/backfill-payment-ids.md) (#759)
- [Playbook de soporte](../soporte/playbook-soporte.md)

Todo cambio en prod necesita el OK explícito de Gonzalo y un backup verificado, como dicen los runbooks.

## 9. Pendientes

TODO (#901): actualizar esta guía cuando exista el rol de plataforma (#729), la aprobación o suspensión de tiendas, los planes y la gestión del personal.
