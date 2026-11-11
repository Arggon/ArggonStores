# Capítulo 3: Guía del encargado (Manager) (borrador)

> Basado en el código de `dev` (0bfdf10d). Lo marcado **TODO** falta confirmar.

Esta guía es para el dueño o encargado de la tienda (rol **Manager**). Cubre el día a día del panel después de los primeros pasos del capítulo 1, los turnos de caja y los reportes. Todo el panel (`/inventory/...`) es solo para Managers: si entra otro rol, la app lo manda al inicio.

## 1. Panel y navegación
En el menú lateral tenés, en este orden:

| Menú | Pantalla | Dirección |
|---|---|---|
| **Panel** | Panel de inventario | `/inventory` |
| **Inventario** | Productos y stock | `/inventory/products` |
| **Pedidos** | Pedidos online | `/inventory/orders` |
| **Ventas** | Historial de ventas | `/inventory/sales-history` |
| **Caja** | Turnos de caja | `/inventory/cash-shifts` |
| **Reconciliación** | Reconciliación de caja | `/inventory/cash-reconciliation` |
| **Mi tienda** | Detalles de la tienda | `/inventory/store-details` |
| **Configuración** | Configuración de la tienda | `/inventory/store-settings` |
| **Clientes** | Clientes | `/inventory/customers` |
| **Reportes** | Reportes | `/inventory/reports` |

Arriba también tenés **Ver POS** (abre el POS), **Ver tienda online** y **Cerrar sesión**.

En pantallas chicas o con letra grande, el menú lateral se esconde y lo abrís con el botón **Menú de navegación**. Se cierra solo al elegir una opción o con la tecla Escape.

## 2. Productos y categorías (menú Inventario)
### Categorías
Cada producto necesita una categoría. Tocá **Gestionar categorías**, escribí en **Nueva categoría...** y tocá **Agregar**. Desde la misma ventana podés editar o eliminar categorías.

### Agregar productos
1. Tocá **Agregar producto**. Se abre el **Catálogo global de productos** ("Seleccioná productos para agregar a tu inventario").
2. Buscá por nombre o código de barras, marcá los que vendés y tocá **Agregar seleccionados**.
3. Si no está en el catálogo, tocá **¿Producto no encontrado? Agregar nuevo** y completá:
   - **Código de barras** (opcional);
   - nombre (obligatorio);
   - **Descripción** (opcional);
   - precio (mayor a 0, con punto decimal, por ejemplo 10.5);
   - **Tasa de impuesto (%)**: porcentaje, por ejemplo 21 = 21%, entre 0% y 100%;
   - **Tipo de unidad**: **Unidad** o **Peso**;
   - **Categoría** (obligatoria).

### Buscar, editar y eliminar
- Buscá con **Buscar por nombre o código...** y filtrá con **Todas las categorías**.
- La tabla muestra **Producto**, **Código**, **Precio**, **Stock** y **Estado** (**Activo** o **Inactivo**).
- Con el lápiz (**Editar producto**) cambiás los datos y tocás **Guardar cambios**. Ahí mismo está **Eliminar producto**, que pide confirmación ("Eliminarás este producto permanentemente de tu registro de inventario").
- Si ves un ícono de advertencia en un producto, su tasa de impuesto es inválida: editalo para corregirla.

## 3. Stock y precios de tu tienda
En la tabla de **Inventario**:
- Tocá el **precio** para abrir **Editar precio** y tocá **Guardar**. Este es el precio de tu tienda. En el formulario del producto, el precio base de catálogo no se edita: usá este botón.
- Tocá el **stock** para abrir **Editar stock** y tocá **Guardar**.

El stock se muestra en rojo cuando es menor a 10.

TODO: la app no tiene una pantalla de historial de precios. Actualizar si se agrega.

## 4. Clientes
En **Clientes** (`/inventory/customers`):
- **Nuevo cliente**: cargá **Nombre y apellido** (obligatorio), **DNI o CUIT**, **Email**, **Teléfono** y **Notas**, y tocá **Guardar**.
- Buscá por nombre, DNI/CUIT, email o teléfono.
- En cada fila: **Historial de compras**, **Editar** y **Eliminar**. Al eliminar un cliente no se borran sus pedidos.

**Compras** y **Total gastado** suman las ventas del mostrador asignadas al cliente en el POS y los pedidos online pagados hechos con el mismo email. Las ventas a Consumidor Final no se asocian a nadie. El historial muestra las últimas 50 compras.

Los clientes que cargás acá son los que el cajero puede elegir en el POS (el cajero no puede crearlos).

## 5. Pedidos online
En **Pedidos** (`/inventory/orders`) ves los pedidos de la tienda online.

**Estados:** **Pendiente de pago**, **Pagada**, **Completada** y **Anulada**. Filtrá con **Todos los estados**. El estado **Reembolsado** lo asigna la app después de un reembolso total o contracargo (ver más abajo).

**Acciones en cada pedido:**
- **Pendiente de pago**: **Marcar como Pagado**.
- **Pagada**: **Completar** (por ejemplo, cuando el cliente lo retiró o se lo entregaste).
- **Cancelar**, mientras el pedido no esté anulado ni reembolsado.

Tocá un pedido para ver **Detalles del pedido**: información del cliente, detalles de envío y artículos.

### Pedidos que necesitan atención
El botón **Necesita atención** filtra los pedidos con una alerta. El número es el total de la tienda, no el de la página. Al abrir uno, un aviso te dice qué pasó y qué hacer:

| Etiqueta | Aviso | Qué hacer |
|---|---|---|
| **Reembolso pendiente** | "Pedido cancelado con pago aprobado: reembolsalo en Mercado Pago." | Devolvé el pago desde Mercado Pago. |
| **Cobro duplicado** | "Cobro duplicado: el cliente pagó más de una vez. Reembolsá el pago que sobra en Mercado Pago." | Devolvé el pago de más desde Mercado Pago. |
| **En mediación** | "Pago en mediación en Mercado Pago: respondé el reclamo desde tu cuenta de Mercado Pago." | Respondé el reclamo en Mercado Pago. |
| **Reembolso parcial** | "Reembolso parcial en Mercado Pago: si te devolvieron mercadería, elegí qué reponer al marcar como resuelto. Si no elegís nada, se resuelve la alerta sin tocar el stock." | Al marcar como resuelto, elegí las líneas y cantidades a reponer. Dejá todo en 0 para cerrar la alerta sin tocar el stock. |
| **Reembolsado** | "Pago reembolsado en Mercado Pago. El pedido quedó como Reembolsado." | Solo informativo. Ver [Reembolsos y contracargos](#reembolsos-contracargos-y-el-estado-reembolsado). |
| **Contracargo** | "Contracargo: el cliente desconoció el pago en Mercado Pago. El pedido quedó como Reembolsado." | Solo informativo. Ver [Reembolsos y contracargos](#reembolsos-contracargos-y-el-estado-reembolsado). |

El aviso lista los **Pagos en Mercado Pago** con su número. La app **no devuelve plata**: el reembolso lo hacés vos desde tu cuenta de Mercado Pago. Cuando lo resolviste, tocá **Marcar como resuelto** ("Pedido marcado como resuelto"). Si la alerta cambió mientras la mirabas, actualizá el pedido y probá de nuevo.

### Reembolsos, contracargos y el estado Reembolsado
La app se entera de los reembolsos, contracargos y mediaciones por los avisos de Mercado Pago. **No devuelve plata por su cuenta**: los reembolsos los hacés vos (o los resuelve Mercado Pago) desde tu cuenta de Mercado Pago.

| Qué pasó en Mercado Pago | Qué hace la app |
|---|---|
| Reembolso total o contracargo de un pedido **Pagada** | El pedido pasa a **Reembolsado**, el stock se repone **automáticamente una sola vez** y aparece la alerta **Reembolsado** o **Contracargo**. Si el pedido tenía una venta registrada, esa venta queda anulada. |
| Reembolso total o contracargo de un pedido **Completada** | Solo aparece la alerta y se registra el monto reembolsado. El estado y el stock no cambian: vos decidís qué hacer con la mercadería devuelta. |
| Pedido pagado dos veces (**Cobro duplicado**) y se reembolsa uno de los pagos | La alerta **Reembolsado** reemplaza a **Cobro duplicado** (la etiqueta "Cobro duplicado" deja de verse). El pedido sigue **Pagada** porque el otro pago lo cubre, y el stock no cambia. |
| Pedido **Anulada** con **Reembolso pendiente**, después reembolsado | La app registra el reembolso en el pago y la alerta **Reembolso pendiente** se resuelve sola. El stock no cambia (ya se repuso al cancelar). |
| **Reembolso parcial** | Solo la alerta (el estado sigue Pagada). Al resolver, elegís qué líneas/cantidades reponer; por defecto no se repone nada. Un reembolso total posterior solo repone lo que falte. |
| **En mediación** | Solo la alerta. El estado y el stock no cambian. |

> **Ojo con el texto de la alerta:** hoy las alertas **Reembolsado** y **Contracargo** siempre dicen "El pedido quedó como Reembolsado.", incluso en pedidos **Completada** o con **Cobro duplicado**, que no pasan a **Reembolsado**. Es un error de texto conocido. Fijate el **Estado** del pedido: si sigue **Pagada** o **Completada**, ignorá esa frase.

En un pedido **Reembolsado** ves el **Motivo** (**Reembolso** o **Contracargo**) y uno de estos textos:

- "Stock repuesto automáticamente el … (movimiento de entrada en Inventario).": el stock ya volvió solo, como movimiento de entrada. El movimiento aparece en **Panel → Movimientos recientes**. No tenés que hacer nada.
- "El stock de este pedido no se repuso.": el stock no volvió solo. Revisalo y corregilo a mano en **Inventario**. TODO: la nota del movimiento (reembolso o contracargo y el número de pago de Mercado Pago) se guarda, pero hoy la app no la muestra.

Para cerrar cualquiera de estas alertas, revisá el caso y tocá **Marcar como resuelto**.

### Historial de alertas
En el detalle de un pedido que tuvo alertas aparece la sección **Historial de alertas**: cada vez que se abrió o se resolvió una alerta, en orden. Cada línea muestra:

- **Alerta:** o **Resuelta:**, la etiqueta de la alerta (por ejemplo **Cobro duplicado**) y la fecha y hora;
- **· Pago N.º …**: el número de pago de Mercado Pago, cuando la alerta tiene uno;
- **· por …**: quién la marcó como resuelta. Si se resolvió sola (por ejemplo, al registrarse el reembolso de un pedido anulado), no aparece nadie.

El número de pago y quién la resolvió **solo los ve el rol Encargado**; el resto del personal ve la línea sin esos datos. Se muestran hasta las últimas 200 entradas. Si la sección no carga, ves "No se pudo cargar el historial de alertas."; actualizá el pedido.

> Las etiquetas del historial son las mismas de la tabla de arriba, así que también vale la nota sobre el texto de **Reembolsado**/**Contracargo** (#864).

## 6. Historial de ventas y anulaciones
En **Ventas** (`/inventory/sales-history`) ves las ventas del mostrador.
- Filtrá con **Desde:** y **Hasta:** y buscá por recibo o cajero.
- Arriba ves **Ingresos totales**, **Transacciones** y **Venta promedio**, comparados con el período anterior.
- La tabla muestra **Recibo**, **Cajero**, **Estado** (**Completada** o **Anulada**), **Método de pago**, **Total** y **Fecha**.
- Tocá una venta para ver el **Detalle de venta** con productos, subtotal, impuestos, total y, en efectivo, el efectivo recibido y el cambio.
- **Reimprimir recibo**: el ícono de impresora.

**Anular una venta:** tocá **Anular** (o **Anular venta** en el detalle) y confirmá "¿Querés anular esta venta?". Al anularla:
- la venta queda como **Anulada** y su stock vuelve al inventario;
- si se pagó en efectivo, la anulación queda registrada en el turno de caja.

La anulación no hace un reembolso en Mercado Pago. Si la venta fue con tarjeta, devolvé el pago desde tu cuenta de Mercado Pago. TODO: confirmar el procedimiento recomendado.

## 7. Datos de la tienda (menú Mi tienda)
En **Detalles de la tienda** (`/inventory/store-details`) editás:
- **Nombre de la tienda**, **Dirección (opcional)** y **Subdominio**;
- **Mensaje del pie de página**: se muestra al pie de la tienda online. Dejalo vacío para no mostrar ninguno;
- **Datos fiscales del ticket**: **CUIT (11 dígitos)**, **Razón social**, **Condición frente al IVA**, **Ingresos Brutos (n.º o condición)** e **Inicio de actividades**.

Tocá **Guardar**. Recordá que el recibo sigue diciendo **DOCUMENTO NO VÁLIDO COMO FACTURA**. TODO: actualizar cuando exista la facturación electrónica (ARCA).

## 8. Configuración de la tienda
> Para Mercado Pago (vinculación, estados y cobro con tarjeta), ver el [capítulo 7](07-mercado-pago.md).

En **Configuración de la tienda** (`/inventory/store-settings`):
- **Exigir aprobador independiente**: viene activado. Con esta opción activada, nadie puede aprobar ni ajustar su propio cierre de caja (ver sección 10).
- **Ventas con envío a domicilio**: si lo desactivás, la tienda online solo ofrece retiro en tienda.
- **Zona horaria de la tienda**: se usa en los cierres de caja y en los horarios que ves. Con **Sin configurar (usar zona del navegador)**, se usa la de tu navegador.
- **Mercado Pago**: estado **Configurado**, **No configurado** o **Requiere reautorización**. Con **Conectar cuenta Mercado Pago** (o **Reautorizar cuenta Mercado Pago**) vinculás la cuenta. También podés usar **Ingresar credenciales manualmente** (**Access Token**, **Public Key** y **Modo**: **Sandbox (pruebas)** o **Producción**). Activá **Cobrar con tarjeta (Mercado Pago)** para ofrecer "Tarjeta (Mercado Pago)" en el POS y en la tienda online.

Tocá **Guardar** para aplicar los cambios.

## 9. Usuarios
Hoy **no se pueden crear cajeros ni otros usuarios desde la app**. El Manager que registró la tienda puede usar el POS (**Ver POS**). TODO: actualizar cuando exista el alta de cajeros.

## 10. Turnos de caja
### Cómo funciona un turno
1. El cajero abre el turno en el POS con un monto inicial.
2. Durante el turno se registran ventas en efectivo, ingresos, retiros y anulaciones.
3. Al cerrar, el cajero declara el efectivo contado. El turno queda **Pendiente** de reconciliación.

### Historial de turnos (menú Caja)
En **Turnos de caja** (`/inventory/cash-shifts`) filtrás con **Desde:** y **Hasta:** y ves **Cajero**, **Apertura**, **Cierre**, **Monto inicial**, **Esperado**, **Final**, **Diferencia** y **Estado** (**Abierto** o **Cerrado**).

Con **Ver reporte** abrís el **Reporte de turno**: apertura, cierre (o "En curso"), **Transacciones**, **Ventas en efectivo**, **Ingresos (Pay In)**, **Retiros (Pay Out)**, **Anulaciones (Void)**, **Balance esperado**, **Balance final declarado** y **Diferencia**.

### Reconciliación de caja (menú Reconciliación)
En **Reconciliación de caja** (`/inventory/cash-reconciliation`) ves los cierres **Pendiente**s con **Saldo esperado**, **Declarado** y **Diferencia**.
- **Aprobar**: confirmá con **Sí** ("¿Aprobar este cierre?"). Vas a ver "Cierre aprobado".
- **Ajustar**: se abre **Ajustar cierre de caja**. Cargá el **Nuevo saldo de cierre** (0 o más, con punto decimal) y una **Nota (opcional)**, y tocá **Ajustar cierre**. Vas a ver "Cierre ajustado".

Si no hay nada pendiente: "No hay cierres pendientes de reconciliación".

### Aprobador independiente
Con **Exigir aprobador independiente** activado, si intentás aprobar o ajustar un turno que vos mismo abriste, la app responde **"No podés reconciliar tu propio turno"**. Hoy no se pueden crear otros usuarios (sección 9), así que si sos el único usuario y usás el POS vos mismo, tenés que desactivar esta opción para reconciliar tus propios turnos. TODO: revisar cuando exista el alta de cajeros.

### Zona horaria y cierres
Las fechas y horas de los turnos se muestran en la zona horaria de la tienda (sección 8).

## 11. Panel (dashboard)
**Panel de inventario** (`/inventory`), "Resumen de tu stock y movimientos":
- **Total SKU**, **Valor del inventario** y **Rotación**;
- **Alertas críticas de stock**: **Sin stock** y **Stock bajo** (stock actual contra el mínimo), con un enlace **Reabastecer** a cada producto;
- **Stock por categoría** (gráfico);
- **Movimientos recientes**: **Producto**, **Tipo**, **Cantidad**, **Usuario** y **Fecha**.

## 12. Reportes
**Reportes** (`/inventory/reports`): "Ventas, caja y stock de tu tienda en el período que elijas".
- Período: **Hoy**, **7 días** o **30 días**, o elegí **Desde** y **Hasta**. Por defecto muestra los últimos 7 días. El rango puede tener hasta 366 días.
- Totales: **Ventas totales**, **Cantidad de ventas**, **Ticket promedio** y **Efectivo / tarjeta**.
- **Ventas por día**: un gráfico de ventas por día del período.
- **Productos más vendidos**: **Producto**, **Cantidad** y **Facturado**.
- **Stock**: **Productos activos**, **Sin stock** y **Stock bajo**, con la lista de productos bajo el mínimo (**Stock** y **Mínimo**). Muestra el estado actual y no depende del período.
- **Turnos de caja**: los turnos del período con **Cajero**, **Apertura**, **Cierre**, **Esperado**, **Contado** y **Diferencia**.

Si el rango no es válido, vas a ver "No pudimos armar el reporte" con el motivo (por ejemplo, "Revisá el rango de fechas.").

Los totales, el gráfico y los productos más vendidos cuentan solo las ventas del mostrador (POS) **completadas**: no suman las ventas anuladas ni los pedidos de la tienda online.
