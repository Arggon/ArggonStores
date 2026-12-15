# Capítulo 9: Alta de tienda, de cero a vender (borrador)

> Basado en el código de `dev`. Es una lista de pasos: el detalle de cada uno está en el capítulo que se enlaza. Lo marcado **TODO** falta confirmar.

Seguí los pasos en orden. Cuando termines, tu tienda puede vender en el mostrador y online.

## 1. Creá tu cuenta y tu tienda
- [ ] Entrá a **Comenzá a vender** (`/marketplace/start-selling`) y tocá **Crear mi tienda**.
- [ ] Completá **Nombre de la tienda**, **Subdominio**, **Dirección**, **Teléfono**, **Email**, **CUIT**, **Usuario** y **Contraseña**.
- [ ] En el paso de confirmación, aceptá el **Acuerdo con el Comercio** (`/acuerdo`), el **Anexo A — Encargado de tratamiento (DPA / Ley 25.326)** (`/dpa`) y —cuando la instancia lo solicita— la casilla de consentimiento de transferencia internacional de datos (con enlace a `/privacy`), y confirmá. Si el texto del consentimiento cambia mientras la página está abierta, recargá la página, leelo de nuevo y volvé a marcar la casilla.
- [ ] La tienda queda publicada al instante y tu cuenta queda como **Manager** (encargado).

Detalle y reglas del subdominio: [capítulo 1, paso 1](01-primeros-pasos-duenio.md).

## 2. Entrá al panel
- [ ] Entrá en `/login` con tu usuario y contraseña. Como Manager ves todo el panel (`/inventory`).

Menú y navegación: [capítulo 3, sección 1](03-guia-encargado.md).

## 3. Completá los datos de la tienda
- [ ] En **Mi tienda** (`/inventory/store-details`) revisá el nombre, la dirección y el subdominio, y cargá el **Mensaje del pie de página** si querés.
- [ ] Cargá los **Datos fiscales del ticket** (**CUIT (11 dígitos)**, **Razón social**, **Condición frente al IVA**, **Ingresos Brutos** e **Inicio de actividades**).

Detalle: [capítulo 3, sección 7](03-guia-encargado.md). El ticket no reemplaza a la factura: [capítulo 5](05-ticket-y-factura.md).

## 4. Configurá la tienda
- [ ] En **Configuración** (`/inventory/store-settings`) elegí la **Zona horaria de la tienda** (para Argentina, Buenos Aires).
- [ ] Decidí si ofrecés **Ventas con envío a domicilio** (si no, la tienda online solo ofrece retiro).
- [ ] Revisá **Exigir aprobador independiente**: viene activado. Si vas a ser el único usuario, leé el paso 6.
- [ ] Tocá **Guardar**.

Detalle: [capítulo 3, sección 8](03-guia-encargado.md).

## 5. Cargá tus primeros productos y el stock
- [ ] En **Inventario** (`/inventory/products`) creá primero las categorías: cada producto necesita una.
- [ ] Cargá cada producto con nombre, precio mayor a 0, alícuota de IVA y categoría. El código de barras, la descripción y el stock son opcionales.
- [ ] Revisá el stock y los precios de tu tienda.

Detalle: [capítulo 1, paso 4](01-primeros-pasos-duenio.md) y [capítulo 3, secciones 2 y 3](03-guia-encargado.md). Por ahora los productos se cargan de a uno.

## 6. Personal y roles
- Hay dos roles en el panel: **Manager** (todo el panel y el POS) y **Cajero** (POS).
- Hoy **no se pueden crear cajeros ni otros usuarios desde la app**: el menú del panel no tiene una sección de usuarios. Mientras tanto, vos como Manager usás el POS.
- [ ] Si sos el único usuario, desactivá **Exigir aprobador independiente** en **Configuración**. Si no, no vas a poder aprobar tus propios cierres de caja ("No podés reconciliar tu propio turno").

Detalle: [capítulo 1, "¿Y los cajeros?"](01-primeros-pasos-duenio.md) y [capítulo 3, secciones 9 y 10](03-guia-encargado.md). TODO: actualizar cuando exista el alta de cajeros.

## 7. Hacé tu primera venta en el POS
- [ ] Abrí el **POS** (`/pos`) y, en **Abrir turno de caja**, cargá el **Monto inicial**.
- [ ] Agregá productos (búsqueda o código de barras), cobrá en **Efectivo** y entregá el recibo.
- [ ] Al final del día cerrá el turno y aprobalo en **Reconciliación** (`/inventory/cash-reconciliation`).

Detalle: [capítulo 1, paso 6](01-primeros-pasos-duenio.md), [capítulo 2](02-guia-cajero-pos.md) y [capítulo 3, sección 10](03-guia-encargado.md).

## 8. Vinculá Mercado Pago (opcional)
- [ ] En **Configuración**, sección **Mercado Pago**, vinculá tu cuenta.
- [ ] Activá **Cobrar con tarjeta (Mercado Pago)** para cobrar con tarjeta en el POS y en la tienda online.

Detalle: [capítulo 1, paso 5](01-primeros-pasos-duenio.md) y [capítulo 3, sección 8](03-guia-encargado.md). La guía completa de Mercado Pago está en el [capítulo 7](07-mercado-pago.md).

## 9. Compartí tu tienda online
- [ ] Tu tienda online está en `/storefront/{tu-subdominio}` (también se abre en `/marketplace/stores/{tu-subdominio}`) y tu ficha del marketplace en `/marketplace/stores/{tu-subdominio}/detail`.
- [ ] Hacé una compra de prueba para ver lo que ve el cliente.

Detalle: [capítulo 1, paso 7](01-primeros-pasos-duenio.md). Lo que ve el cliente está en el [capítulo 6](06-guia-cliente-compras.md) y su cuenta en el [capítulo 8](08-guia-cliente-cuenta.md). TODO: el dominio de producción.

## Pendiente
- TODO: dominio de producción para las direcciones de la tienda.
- TODO: alta de cajeros y otros usuarios.
- TODO: canales de soporte para comercios nuevos.
