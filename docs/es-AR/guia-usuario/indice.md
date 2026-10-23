# Guía de uso de ArggonStores: índice (borrador)

> Basado en el código de `dev` (d37fc450). Los capítulos marcados con ✏️ ya tienen borrador.

## Parte 1: Dueño o encargado (Manager)
1. ✏️ Primeros pasos: registrá tu tienda, entrá, configurala, cargá productos, vinculá Mercado Pago, hacé tu primera venta y compartí tu tienda online (`01-primeros-pasos-duenio.md`)
2. Panel y navegación: menú lateral, menú desplegable en pantallas chicas o con letra grande
3. Productos y categorías: alta, edición, baja, código de barras, catálogo (`/inventory/products`)
4. Stock y precios por tienda: inventario, cambio de precio, historial de precios
5. Clientes: alta, edición, historial de compras (`/inventory/customers`)
6. Pedidos online: lista en vivo, cambio de estado (`/inventory/orders`)
7. Historial de ventas y anulaciones (`/inventory/sales-history`)
8. Datos de la tienda (`/inventory/store-details`)
9. Configuración de la tienda (`/inventory/store-settings`): aprobador independiente, envío a domicilio, zona horaria, Mercado Pago
10. Usuarios: hoy no hay alta de cajeros desde la app (TODO cuando exista)

## Parte 2: Cajero (POS) — ✏️ `02-guia-cajero-pos.md`
1. Abrir el turno de caja
2. ✏️ Vender: búsqueda, código de barras, agregar ítems, asociar cliente
3. Cobrar: efectivo o tarjeta (Mercado Pago)
4. Ticket y vista previa del ticket
5. Ingresos y retiros de efectivo
6. Pedidos online pendientes desde el POS
7. Cerrar el turno

## Parte 3: Cliente de la tienda online
1. Encontrar una tienda o un producto en el marketplace (`/marketplace`)
2. Comprar en la tienda (`/storefront/{subdominio}`): carrito y checkout
3. Envío a domicilio o retiro en tienda
4. Pagar con Mercado Pago
5. Tu cuenta: registro, perfil, direcciones, mis pedidos (`/account/...`)

## Parte 4: Mercado Pago
1. Vincular la cuenta (OAuth) desde Configuración
2. Activar "Cobrar con tarjeta"
3. Cobros en el POS y en la tienda online
4. Qué hacer si un pago no se acredita (webhooks fallidos y reencolado, solo Manager)
5. TODO: comisiones, reintegros y devoluciones

## Parte 5: Turnos de caja
1. Cómo funciona un turno (apertura, movimientos, cierre)
2. Reconciliación de caja (menú **Reconciliación**): aprobar o ajustar cierres (`/inventory/cash-reconciliation`)
3. Aprobador independiente: nadie aprueba su propio cierre
4. Reporte del turno
5. Zona horaria y cierres

## Parte 6: Reportes y dashboard
1. Dashboard (`/inventory`)
2. Reportes (`/inventory/reports`): TODO, detallar cada reporte
3. Productos más vendidos y estadísticas de ventas

## Parte 7: Preguntas frecuentes
- ¿Por qué no veo Reportes? (solo Manager)
- ¿Por qué no me deja aprobar mi propio cierre?
- No aparece "Tarjeta (Mercado Pago)" al cobrar
- Mi tienda online solo ofrece retiro
- Uso letra grande y el menú se esconde: es a propósito
- TODO: completar con consultas reales de soporte

## Anexos
- Glosario
- Roles y permisos (tabla)
- Contacto y soporte: TODO
