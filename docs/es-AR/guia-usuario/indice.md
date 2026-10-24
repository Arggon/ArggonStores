# Guía de uso de ArggonStores: índice (borrador)

> Basado en el código de `dev` (0bfdf10d). Los capítulos marcados con ✏️ ya tienen borrador.

## Parte 1: Dueño o encargado (Manager) — ✏️ `01-primeros-pasos-duenio.md` y `03-guia-encargado.md`
1. ✏️ Primeros pasos: registrá tu tienda, entrá, configurala, cargá productos, vinculá Mercado Pago, hacé tu primera venta y compartí tu tienda online (`01-primeros-pasos-duenio.md`)
2. ✏️ Panel y navegación: menú lateral, menú desplegable en pantallas chicas o con letra grande (`03-guia-encargado.md` §1)
3. ✏️ Productos y categorías: alta desde el catálogo, edición, baja, código de barras (`/inventory/products`, §2)
4. ✏️ Stock y precios por tienda (§3). TODO: historial de precios (no hay pantalla)
5. ✏️ Clientes: alta, edición, historial de compras (`/inventory/customers`, §4)
6. ✏️ Pedidos online: estados, acciones, pedidos que necesitan atención, historial de alertas y reembolsos o contracargos (`/inventory/orders`, §5)
7. ✏️ Historial de ventas y anulaciones (`/inventory/sales-history`, §6)
8. ✏️ Datos de la tienda, menú **Mi tienda** (`/inventory/store-details`, §7)
9. ✏️ Configuración de la tienda (`/inventory/store-settings`, §8): aprobador independiente, envío a domicilio, zona horaria, Mercado Pago
10. ✏️ Usuarios: hoy no hay alta de cajeros desde la app (§9, TODO cuando exista)

## Parte 2: Cajero (POS) — ✏️ `02-guia-cajero-pos.md`
1. Abrir el turno de caja
2. ✏️ Vender: búsqueda, código de barras, agregar ítems, asociar cliente
3. Cobrar: efectivo o tarjeta (Mercado Pago)
4. Ticket y vista previa del ticket
5. Ingresos y retiros de efectivo
6. Pedidos online pendientes desde el POS
7. Cerrar el turno

## Parte 3: Cliente de la tienda online — ✏️ `06-guia-cliente-compras.md` (ítems 1-4)
1. ✏️ Encontrar una tienda o un producto en el marketplace (`/marketplace`)
2. ✏️ Comprar en la tienda (`/storefront/{subdominio}`): carrito y checkout
3. ✏️ Envío a domicilio o retiro en tienda
4. ✏️ Pagar con Mercado Pago
5. ✏️ Tu cuenta (`08-guia-cliente-cuenta.md`): registro, perfil, direcciones, mis pedidos (`/account/...`)

## Parte 4: Mercado Pago — ✏️ `07-mercado-pago.md` (ítems 1-3)
1. ✏️ Vincular la cuenta (OAuth) desde Configuración
2. ✏️ Activar "Cobrar con tarjeta"
3. ✏️ Cobros en el POS y en la tienda online
4. Qué hacer si un pago no se acredita (webhooks fallidos y reencolado, solo Manager)
5. TODO: comisiones, reintegros y devoluciones

## Parte 5: Turnos de caja — ✏️ `03-guia-encargado.md` §10
1. Cómo funciona un turno (apertura, movimientos, cierre)
2. Reconciliación de caja (menú **Reconciliación**): aprobar o ajustar cierres (`/inventory/cash-reconciliation`)
3. Aprobador independiente: nadie aprueba su propio cierre
4. Reporte del turno (menú **Caja**, **Ver reporte**)
5. Zona horaria y cierres

## Parte 6: Reportes y dashboard — ✏️ `03-guia-encargado.md` §11 y §12
1. Panel (`/inventory`)
2. Reportes (`/inventory/reports`): totales, ventas por día, productos más vendidos, stock y turnos de caja
3. Productos más vendidos y estadísticas de ventas

## Parte 7: Preguntas frecuentes ([capítulo 4](04-preguntas-frecuentes.md))
- ¿Por qué no veo Reportes? (solo Manager)
- ¿Por qué no me deja aprobar mi propio cierre?
- No aparece "Tarjeta (Mercado Pago)" al cobrar
- Mi tienda online solo ofrece retiro
- Uso letra grande y el menú se esconde: es a propósito
- TODO: completar con consultas reales de soporte

## Parte 8: El ticket no es una factura ([capítulo 5](05-ticket-y-factura.md))
- Qué es el ticket del POS y la leyenda DOCUMENTO NO VÁLIDO COMO FACTURA
- Cómo facturar mientras tanto con las herramientas de ARCA

## Parte 9: Alta de tienda, de cero a vender — ✏️ [capítulo 9](09-alta-de-tienda.md)
- Lista de pasos para un comercio nuevo: cuenta y tienda, datos y configuración, productos y stock, personal y roles, primera venta en el POS, Mercado Pago y tienda online

## Anexos
- Referencia de la API HTTP (para integraciones): [referencia-api](../referencia-api/indice.md)
- Glosario
- Roles y permisos (tabla)
- Contacto y soporte: [SUPPORT.md](../../../SUPPORT.md) (canales TODO) y [playbook de soporte](../soporte/playbook-soporte.md)

Guía para operar la plataforma: [guía de administración](../guia-admin/indice.md).
