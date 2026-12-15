# Capítulo 8: Guía del cliente: tu cuenta (borrador)

> Basado en el código de `dev` (67f8c7f2). Lo marcado **TODO** falta confirmar.

Con una cuenta podés guardar tus datos y direcciones y ver tus pedidos de todas las tiendas. No es obligatoria: también podés comprar como invitado (ver la [guía de compras, capítulo 6](06-guia-cliente-compras.md)).

## 1. Creá tu cuenta (`/account/register`)
1. En **Iniciar sesión** tocá **Registrate**, o entrá a `/account/register`.
2. En **Crear cuenta** completá **Nombre completo**, **Email**, **Teléfono (opcional)**, **Contraseña** y **Confirmar contraseña**. La contraseña necesita "Mínimo 8 caracteres, con al menos una letra y un dígito.".
3. Marcá la casilla de consentimiento de transferencia internacional de datos (empieza con "Consiento expresamente que mis datos personales se transfieran a...", con un enlace a **Política de privacidad** en `/privacy`). Esta casilla solo aparece cuando la instancia transfiere datos personales al exterior (`Privacy:InternationalTransfer:Enabled` activado).
4. Tocá **Crear cuenta**. Entrás directo a **Mi perfil**.

Mensajes posibles: "El nombre completo es obligatorio.", "Ingresá un email válido.", "Las contraseñas no coinciden." y "Tenés que consentir la transferencia de tus datos personales para crear la cuenta.".

Si el texto del consentimiento cambia mientras tenés abierta la página `/account/register`, al enviar se rechaza la versión anterior con: "El texto del consentimiento para transferir tus datos personales cambió. Recargá la página, leelo de nuevo y volvé a marcar la casilla.". Recargá la página, leé el nuevo texto, volvé a marcar la casilla y enviá de nuevo.

## 2. Iniciá sesión (`/login`)
1. Entrá a `/login` (la dirección vieja `/account/login` te lleva ahí) o tocá **Iniciá sesión** en el carrito de una tienda.
2. Completá **Usuario o email** y **Contraseña** y tocá **Iniciar sesión**. Si los datos no coinciden ves "Usuario, email o contraseña inválidos".
3. Si ya estabas adentro ves "Ya iniciaste sesión." con links a tu perfil y tus pedidos.

Si entrás a una página de tu cuenta sin sesión, ves **Iniciá sesión** ("Necesitás una cuenta para ver esta página.").

TODO: recuperar la contraseña. No hay opción en la app.

## 3. Tu perfil (`/account/profile`)
En **Mi perfil**:
- **Datos personales**: cambiá **Nombre completo** y **Teléfono** y tocá **Guardar cambios** ("Perfil actualizado.").
- **Cambiar contraseña**: completá **Contraseña actual** y **Nueva contraseña** y tocá **Actualizar contraseña**. Ves "Contraseña actualizada. Las demás sesiones fueron cerradas.".

## 4. Tus direcciones
En **Mi perfil**, sección **Direcciones guardadas**:
1. En **Agregar dirección** completá **Etiqueta** (por ejemplo, Casa), **Dirección**, **Ciudad** y **Estado / provincia**, y si querés **Dirección línea 2** y **Código postal**. Podés tildar **Usar como dirección predeterminada**.
2. Tocá **Agregar dirección**.
3. En cada dirección podés tocar **Predeterminar**, **Editar** o **Eliminar**. La predeterminada muestra **Predeterminada**.

También podés guardar una dirección al comprar, con **Guardar esta dirección en mi perfil**, y elegir una guardada en el checkout.

## 5. Mis pedidos (`/account/orders`)
**Mis pedidos** es "Tu historial en todas las tiendas.". Cada fila muestra el número de **Pedido**, la tienda, la fecha, el estado y el total. Si hay más, tocá **Cargar más**. Sin pedidos ves "Todavía no tenés pedidos. ¡Explorá las tiendas del marketplace!".

Tocá un pedido para ver el detalle: los productos, **Subtotal**, **Impuestos**, **Total**, la **Entrega** (**Envío a domicilio** o **Retiro en tienda**) y el **Pago** (**Tarjeta (Mercado Pago)** o **Efectivo al retirar**).

- Pedido con tarjeta pendiente de pago: aparece **Pagar ahora** ("Te vamos a redirigir a Mercado Pago para completar el pago."). Si falla ves "No se pudo iniciar el pago del pedido.". TODO: confirmar si acá también pasa el error de reintento de pago ([#885](https://github.com/Arggon/ArggonStores/issues/885)).
- Pedido en efectivo pendiente: "Este pedido se paga en efectivo al retirar. Te esperamos en la tienda para completarlo.".
- Si el pedido no es tuyo o el link está incompleto: "No encontramos este pedido.".

### Qué significa cada estado
| Estado | Qué significa |
|---|---|
| **Pendiente de pago** | La tienda todavía no recibió el pago. |
| **Pagada** | El pago se acreditó y la tienda prepara el pedido. |
| **Completada** | La tienda entregó el pedido o lo retiraste. |
| **Anulada** | La tienda lo canceló o venció el tiempo para pagar. |
| **Fallida** | El pago fue rechazado. Hacé un pedido nuevo (#885). |
| **Reembolsado** | El pago se devolvió por completo o hubo un contracargo. |

TODO: el estado **Borrador** existe en el código, pero no está confirmado cuándo lo ve un cliente.

## 6. Exportar tus datos o eliminar tu cuenta

En **Mi perfil** hay dos secciones al final:

- **Exportar mis datos:** descarga un archivo con tus datos (cuenta, direcciones y pedidos). Si falla, aparece "No pudimos descargar tus datos. Intentá de nuevo.".
- **Eliminar mi cuenta:** pide confirmar la contraseña y, al tocar **Eliminar mi cuenta definitivamente**, borra la cuenta de forma permanente. Si falla, aparece "No pudimos eliminar la cuenta. Intentá de nuevo.".
