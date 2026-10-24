# Capítulo 7: Mercado Pago (borrador)

> Basado en el código de `dev` (f31c9223). Lo marcado **TODO** falta confirmar.

Este capítulo es para el Manager. Todo se configura en **Configuración de la tienda** (`/inventory/store-settings`), sección **Mercado Pago** ("Vinculá una cuenta de Mercado Pago para cobrar con tarjeta en el POS y la tienda en línea.").

## 1. Vinculá tu cuenta
Tenés dos formas.

**Con tu cuenta de Mercado Pago (recomendado)**
1. Tocá **Conectar cuenta Mercado Pago**. Vas a Mercado Pago, autorizás y volvés a ArggonStores.
2. Si salió bien, ves "Cuenta de Mercado Pago conectada correctamente.". Si no, "No se pudo conectar la cuenta de Mercado Pago.".

El enlace de autorización es de un solo uso: se abre dentro de los 60 segundos y después tenés 10 minutos para autorizar en Mercado Pago, en el mismo navegador. Si tardás, volvé a tocar el botón. Si no se puede generar, ves "No se pudo generar el enlace de autorización.".

**Con credenciales a mano**
1. Tocá **Ingresar credenciales manualmente**. Se abre **Credenciales manuales**.
2. Pegá el **Access Token** y la **Public Key** de tu panel de Mercado Pago. Para reemplazar las credenciales completá los dos campos juntos; si los dejás en blanco se conservan las actuales.
3. Elegí el **Modo**: **Sandbox (pruebas)** o **Producción** (o **(Sin cambio)**).
4. Tocá **Guardar** al pie de la página (el recuadro **Credenciales manuales** no tiene botón propio). Si falta un campo ves "El Access Token es obligatorio para guardar credenciales manuales." o "La Public Key es obligatoria para guardar credenciales manuales.".

Usá **Sandbox (pruebas)** solo para probar; para cobrar de verdad, **Producción**. TODO: link a la página oficial de Mercado Pago sobre credenciales de prueba y de producción.

Con la cuenta vinculada ves **Public Key** (enmascarada), **Modo**, **Origen** (**OAuth (cuenta conectada)** o **Ingreso manual**) y **Última actualización**.

## 2. Estado de la vinculación
TODO: estados del pago (pendiente, aprobado, rechazado) desde el lado del vendedor.

| Estado | Qué significa | Qué hacer |
|---|---|---|
| **Configurado** | La cuenta está vinculada. | Activá **Cobrar con tarjeta (Mercado Pago)** si todavía no lo hiciste. |
| **No configurado** | No hay cuenta vinculada. | Tocá **Conectar cuenta Mercado Pago** o usá **Ingresar credenciales manualmente**. |
| **Requiere reautorización** | La vinculación por OAuth se renueva sola, pero pasaron más de 180 días sin una renovación exitosa. Ves "La conexión con tu cuenta venció. Reautorizá la cuenta para que ArggonStores pueda renovar el acceso automáticamente." | Tocá **Reautorizar cuenta Mercado Pago** y repetí la autorización. |

## 3. Activá el cobro con tarjeta
1. Con el estado **Configurado**, activá **Cobrar con tarjeta (Mercado Pago)**.
2. Tocá **Guardar**. Ves "Configuración guardada".

Si lo activás sin cuenta vinculada, ves "Para cobrar con tarjeta, primero conectá tu cuenta de Mercado Pago o ingresá las credenciales a mano.".

## 4. Cómo se ve el cobro
- **POS**: al cobrar aparece **Tarjeta (Mercado Pago)** junto a efectivo. El cajero carga la tarjeta en el formulario de Mercado Pago. Ver la [guía del cajero](02-guia-cajero-pos.md).
- **Tienda online**: el cliente confirma el pedido y toca **Pagar ahora** para ir a Mercado Pago. Después de pagar, Mercado Pago no lo devuelve solo a la tienda (TODO: [#884](https://github.com/Arggon/ArggonStores/issues/884)). Si el pago se rechaza no hay reintento: el cliente hace un pedido nuevo (TODO: [#885](https://github.com/Arggon/ArggonStores/issues/885)). En retiro en tienda elige entre **Pagar online (Mercado Pago)** y **Efectivo al retirar**; en envío a domicilio solo hay pago online. Si no se pudo generar el enlace de pago, el cliente ve "La orden se creó pero hubo un error al generar el enlace de pago. Contactá al vendedor.". Sin cobro con tarjeta, el pedido se crea igual y el vendedor coordina el pago con el cliente.

## 5. Pendiente
- TODO: qué hacer si un pago no se acredita (notificaciones fallidas y reencolado). Depende de #837 y #845.
- TODO: comisiones de Mercado Pago. Solo con link a la página oficial de Mercado Pago.
- TODO: reembolsos y contracargos (#847). La app no devuelve plata: el reembolso se hace desde tu cuenta de Mercado Pago. El procedimiento concreto falta confirmar.
