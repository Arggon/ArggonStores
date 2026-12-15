# Capítulo 6: Guía del cliente: encontrá una tienda y comprá online (borrador)

> Basado en el código de `dev` (f31c9223). Lo marcado **TODO** falta confirmar.

Esta guía es para quien compra en una tienda online de ArggonStores. Tu cuenta (registro, perfil, direcciones y **Mis pedidos**) va en un capítulo aparte (TODO).

## 1. Encontrá una tienda o un producto (`/marketplace`)
1. Entrá a `/marketplace`. Arriba ves el buscador **Buscar tiendas o productos...** y abajo **Tiendas destacadas**.
2. Escribí lo que buscás y tocá **Explorar tiendas** (o Enter). Se abre la búsqueda (`/marketplace/stores`) en la pestaña **Productos**; si no hay resultados ves "No se encontraron productos". Si no escribís nada, ves todas las tiendas.
3. En la búsqueda elegís la pestaña:
   - **Tiendas**: cada tienda con su ubicación. Si no hay resultados ves "No se encontraron tiendas".
   - **Productos**: busca en todas las tiendas. Cada producto muestra en qué tiendas está, con precio y stock, y el botón **Ver tienda**.
4. Al tocar una tienda entrás directo a su catálogo. La ficha de la tienda (`/marketplace/stores/{subdominio}/detail`) muestra **Contacto** (teléfono y email, si la tienda los cargó) y el botón **Explorar productos**.

> **Un carrito por tienda.** Cada tienda tiene su propio carrito y cada pedido es de una sola tienda. Si querés comprar en dos tiendas, hacés dos compras separadas, cada una con su propio **Finalizar compra**. La portada dice "Elegí productos de varias tiendas en un solo carrito": ese texto se está corrigiendo.

## 2. Armá tu carrito (`/storefront/{subdominio}`)
1. En el catálogo podés buscar con **Buscar productos...** y filtrar por categoría (**Todas** o una categoría).
2. Tocá **Agregar** en un producto. Si se vende por peso, elegís la cantidad en **Seleccionar cantidad** y tocás **Confirmar**. Si no hay stock ves **Agotado**.
3. Tocando el producto ves su detalle, con la cantidad y **Agregar al carrito**. Si ya tenés todo el stock en el carrito ves "Ya está en tu carrito".
4. El carrito (**Tu carrito**) muestra cada producto, el **Subtotal** y el **Total**. Podés cambiar cantidades o tocar **Eliminar artículo**, y **Deshacer** si te arrepentiste. En el celular abrilo con **Ver carrito**.
5. Podés comprar como invitado o tocar **Iniciá sesión**.

## 3. Completá el pedido: envío o retiro
1. Tocá **Finalizar compra**.
2. En **Datos del pedido** completá **Nombre** y **Email** (obligatorios) y **Teléfono**.
3. En **Entrega** elegí **Envío a domicilio** o **Retiro en tienda**. Si la tienda no hace envíos, no ves esta opción: el pedido es para retirar.
4. Para **Envío a domicilio** completá **Dirección**, **Ciudad** y **Provincia** (obligatorias), y si querés **Dirección línea 2** y **Código postal**. Si iniciaste sesión, podés elegir una dirección guardada o tildar **Guardar esta dirección en mi perfil**.
5. Marcá la casilla de consentimiento de transferencia internacional de datos ("Consiento expresamente que mis datos personales se transfieran a...", con enlace a **Política de privacidad** en `/privacy`), cuando la instancia la muestra (`Privacy:InternationalTransfer:Enabled` activado).
6. Tocá **Confirmar pedido** (o **Cancelar** para volver al carrito).

Si falta algo, la app te avisa: "El nombre y email del cliente son requeridos.", "Para envío a domicilio necesitamos dirección, ciudad y provincia." o "Tenés que consentir la transferencia de tus datos personales para confirmar el pedido.".

Si el texto del consentimiento cambia mientras tenés abierto el checkout, el pedido se rechaza sin perder tu carrito y ves: "El texto del consentimiento para transferir tus datos personales cambió. Recargá la página, leelo de nuevo y volvé a marcar la casilla.". Recargá la página, leé el texto actualizado, volvé a marcar la casilla y confirmá el pedido.

TODO: costo y plazos de envío. La app no los calcula ni los muestra; los define cada tienda.

## 4. Pagá
- **Envío a domicilio**: se paga online con Mercado Pago.
- **Retiro en tienda**: elegís en **Pago** entre **Pagar online (Mercado Pago)** y **Efectivo al retirar**.

Después de **Confirmar pedido** ves la pantalla **Pedido creado** con el número de **Pedido**, el **Total**, el **Estado** y el **Pago**:

| Caso | Qué ves |
|---|---|
| Pago con Mercado Pago | "Tu pedido está en espera de pago." Tocá **Pagar ahora** y la app te lleva a Mercado Pago. |
| Efectivo al retirar | "¡Pedido confirmado!" Pagás en el mostrador al retirar. |
| La tienda no tiene el pago online activado | "Recibimos tu pedido." El vendedor se contacta con vos para coordinar el pago y la entrega. |
| No se pudo generar el link de pago | "La orden se creó pero hubo un error al generar el enlace de pago. Contactá al vendedor." |

Después de pagar, Mercado Pago no te devuelve solo a la tienda. Si tenés cuenta, entrá a **Mis pedidos** y abrí el pedido para ver cómo quedó; como invitado, hoy no hay forma de volver a ver el estado. TODO: falta que la app indique a Mercado Pago a dónde volver ([#884](https://github.com/Arggon/ArggonStores/issues/884)).

En la página del pedido (**Estado del pedido**):
- Pago aprobado: "Orden pagada. ¡Gracias!".
- Pago rechazado o cancelado: "Pago fallido." ("Hubo un problema procesando tu pago. Por favor intentá de nuevo."). No aparece **Pagar ahora**: para comprar, hacé un pedido nuevo.
- Pago pendiente, o si el aviso de Mercado Pago todavía no llegó: ves "Tu pedido está en espera de pago." con **Pagar ahora**, pero hoy al tocarlo aparece "Error inesperado al iniciar el pago.". TODO: error conocido de la app ([#885](https://github.com/Arggon/ArggonStores/issues/885)).
- Si la app no encuentra el pedido: "No encontramos este pedido", con **Volver a la tienda** y **Ver mis pedidos**. Si ya pagaste, revisá tus pedidos.

**Crear otro pedido** vuelve al catálogo.

**Botón de arrepentimiento.** El pie de la tienda online tiene el enlace **BOTÓN DE ARREPENTIMIENTO**, también disponible desde el detalle del pedido en **Mis pedidos**. Solo aparece si la tienda tiene la función activada (`Storefront:WithdrawalRequestsEnabled`): en una tienda sin la función, el enlace no se muestra y los endpoints responden 404. Al usarlo, la app valida que el pedido esté pagado y dentro del plazo; si corresponde, entrega un **código de reclamo** para seguir el trámite, y el comercio lo ve en su bandeja de solicitudes.
