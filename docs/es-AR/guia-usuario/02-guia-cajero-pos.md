# Capítulo 2: Guía del cajero (POS) (borrador)

> Basado en el código de `dev` (66261f3d). Lo marcado **TODO** falta confirmar.

Esta guía es para quien atiende el mostrador con el **POS** (`/pos`).

> **Importante: cuentas de cajero.** El rol **Cajero** existe, pero hoy **no se pueden crear cajeros desde la app**. Los únicos usuarios del panel son el Manager que registró la tienda y un usuario inicial que se configura en la instalación (solo con la base de datos vacía). Mientras tanto, el Manager puede usar el POS con todos los permisos. TODO: actualizar cuando exista el alta de cajeros.

## 1. Abrí el turno de caja
Sin un turno abierto no podés vender: el POS muestra **Abrí tu turno para empezar** ("Necesitás abrir un turno de caja antes de realizar ventas").
1. Tocá el botón de apertura y se abre **Abrir turno de caja**.
2. Cargá el **Monto inicial** (por ejemplo, 20000). Usá punto decimal, por ejemplo 10.5.
3. Si querés, agregá **Notas (opcional)**.
4. Tocá **Abrir turno**. Vas a ver "Turno abierto correctamente".

Arriba vas a ver el estado **Turno abierto** o **Sin turno abierto**. El menú **Turno de caja** también te deja abrirlo con el mensaje "No tenés un turno abierto".

## 2. Vendé
### Buscar y escanear productos
- En **Buscar productos** escaneá el código de barras o escribí el nombre ("Escaneá un código o buscá por nombre...").
- Si escaneás muy rápido, puede aparecer "Escaneo omitido: se está procesando el escaneo anterior". Volvé a escanear ese producto.
- Elegí la cantidad y tocá **Agregar al carrito**. Vas a ver el stock **Disponible**.

### Asociar un cliente
Por defecto la venta es a **Consumidor Final**.
1. En **Cliente**, tocá **Elegir** (o **Cambiar** si ya hay uno) y buscá por **nombre, DNI o teléfono** (al menos 2 caracteres).
2. Elegí el cliente de la lista. Si no aparece: "No encontramos clientes con ese dato".
3. Para sacarlo, tocá **Volver a consumidor final**.

La búsqueda muestra hasta 8 resultados. Desde el POS solo podés buscar y elegir clientes: **no podés crear clientes nuevos**. El alta la hace un Manager con **Nuevo cliente** en **Clientes** (`/inventory/customers`).

### Vista previa
Con **Vista previa** ves el recibo antes de cobrar. Aparece la marca "SOLO VISTA PREVIA — VENTA NO REGISTRADA".

## 3. Cobrá
Tocá **PAGAR AHORA** y se abre **Seleccioná el método de pago**:
- **Efectivo**: cargá el **Efectivo recibido** y el POS calcula el **Cambio**. Si no alcanza, muestra "Insuficiente". Tocá **Completar venta**.
- **Tarjeta (Mercado Pago)**: aparece solo si el Manager vinculó Mercado Pago y activó **Cobrar con tarjeta (Mercado Pago)** en Configuración de la tienda. Completá el pago con el formulario de Mercado Pago. Acepta tarjeta de crédito o débito, de 1 a 12 cuotas. Las marcas y los planes de cuotas que aparecen dependen de Mercado Pago y de la cuenta de la tienda.

## 4. Entregá el recibo
Después de la venta se muestra el recibo:
- **Imprimir recibo térmico**: imprime en una impresora térmica USB conectada a la computadora, directo desde el navegador (WebUSB). Si falla, tocá **Reintentar**.
- **Descargar PDF**: baja el recibo en PDF.
- **Nueva venta**: limpia el POS para la próxima.

Para **reimprimir**:
- en **Pedidos online**, con **Imprimir recibo**;
- en **Historial de ventas** (`/inventory/sales-history`), con **Reimprimir recibo**. Esta pantalla es solo para Managers.

No se puede enviar el recibo por email ni por WhatsApp.

> **El recibo no es una factura.** Hoy el recibo impreso y el PDF llevan la leyenda **DOCUMENTO NO VÁLIDO COMO FACTURA**. La app todavía no emite facturas electrónicas. TODO: actualizar cuando exista la facturación electrónica (ARCA). Cómo facturar mientras tanto: [capítulo 5](05-ticket-y-factura.md).

No hay una lista de impresoras compatibles. Si el navegador no soporta la impresión USB, vas a ver **WebUSB no soportado**. Si no encuentra una impresora, vas a ver **No se encontró una impresora térmica compatible**. Un consejo práctico (no es una garantía): usá Chrome o Edge en una computadora.

## 5. Ingresos y retiros de efectivo
Desde el menú **Turno de caja**:
- **Ingreso** (Ingreso a caja): cargá **Monto** y **Notas** y tocá **Ingresar**.
- **Retiro** (Retiro de caja): por ejemplo, "Pago de servicio". Cargá **Monto** y **Notas** y tocá **Retirar**.

Los dos quedan registrados en el turno y se suman al cierre.

## 6. Pedidos online pendientes
El panel **Pedidos online** muestra los pedidos pendientes de la tienda online y se actualiza solo. El indicador de conexión te dice el estado:
- **En vivo**: las actualizaciones llegan al instante.
- **Reconectando**: se está reconectando sola; las actualizaciones pueden demorar.
- **Sin conexión**: las actualizaciones en vivo están pausadas. Recargá la página; si sigue igual, avisale al encargado para que lo reporte a soporte.

En cada pedido tocá **Ver detalle** para ver cliente, email, total, estado y productos. Los botones dependen del estado del pago:
- **Pagar**: cuando el pago está pendiente.
- **Entregar** e **Imprimir recibo**: cuando el pedido está pagado.
- **Cancelar**: siempre. Si cancelás un pedido pagado, se anula la venta y el stock vuelve al inventario.

Cada acción te pide confirmación.

Si no hay nada: "Sin pedidos pendientes".

## 7. Cerrá el turno
1. En el menú **Turno de caja**, tocá **Corte de caja**. Se abre **Cierre de turno** con:
   - Cajero, Inicio y **Monto inicial**
   - **Ventas en efectivo**, **Ingresos**, **Retiros** y **Anulaciones**
   - **Efectivo esperado**
2. Contá la caja y cargá el **Efectivo declarado**. El POS muestra la **Diferencia**.
3. Tocá **Confirmar cierre**. Vas a ver "Turno cerrado correctamente".

Después, un Manager revisa el cierre en **Reconciliación de caja** (menú **Reconciliación**).

## 8. Lo que solo puede hacer un Manager
- **Anular una venta** (**Anular venta** en Historial de ventas).
- **Aprobar** o **Ajustar** un cierre en **Reconciliación de caja** (menú **Reconciliación**, `/inventory/cash-reconciliation`).
- Con **Exigir aprobador independiente** activado, nadie puede aprobar ni ajustar su propio cierre.
- Ver turnos, reportes, dashboard, clientes y configuración.

## 9. Problemas frecuentes
| Problema | Qué hacer |
|---|---|
| "Abrí tu turno para empezar" | Abrí un turno con el Monto inicial (sección 1). |
| "No se pudo cargar el turno" | Tocá **Reintentar**. Si ya abriste uno, tus datos siguen registrados. |
| "Ingresá un monto válido" | Usá punto decimal, por ejemplo 10.5, sin separador de miles. |
| No aparece **Tarjeta (Mercado Pago)** | El Manager tiene que vincular Mercado Pago y activar el cobro con tarjeta. |
| **WebUSB no soportado** | Usá Chrome o Edge en una computadora, o **Descargar PDF**. |
| **No se encontró una impresora térmica compatible** o falla la impresión | Revisá la conexión USB y tocá **Reintentar**, o usá **Descargar PDF**. |
| Pedidos en **Sin conexión** | Las actualizaciones de pedidos en vivo están pausadas. Recargá la página; si sigue igual, avisale al encargado para que lo reporte a soporte. |
| "Escaneo omitido" | Volvé a escanear el producto. |
