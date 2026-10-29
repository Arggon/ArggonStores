# Playbook de soporte (borrador)

> Basado en el código de `dev` (70353abe). Lo marcado **TODO** falta que Gonzalo lo confirme. Para el uso del día a día, mirá la [guía de usuario](../guia-usuario/indice.md).

Este playbook es para quien atiende consultas de tiendas que usan ArggonStores. Cada caso dice qué preguntar, qué revisar y cuándo escalar a ingeniería.

TODO (Gonzalo): canales de atención, horarios, tiempos de respuesta y dominio de producción. No los inventes: hasta que estén confirmados, no prometas plazos.

## 1. Antes de empezar: qué datos pedir
Pedí siempre:
- **Tienda**: nombre y subdominio.
- **Rol** de quien escribe: **Manager** (dueño o encargado), **Cashier** (cajero) o cliente de la tienda online.
- **Pantalla** y **mensaje exacto** (una captura ayuda).
- **Número de pedido** o **número de recibo**, si aplica.
- **Fecha y hora con zona horaria** (por ejemplo, "23/10/2026 21:10, hora de Buenos Aires").
- Para pagos con tarjeta: el **número de pago de Mercado Pago**, si lo tienen.

**No pidas ni copies datos personales** (DNI, email, teléfono, dirección, datos de tarjeta, contraseñas ni credenciales de Mercado Pago) en el ticket. Si el cliente los manda, no los pegues en el issue.

## 2. Roles
- **Manager**: usa el panel (`/inventory/...`) y también el POS. Es el único que configura la tienda, Mercado Pago, los turnos y los reportes.
- **Cashier**: usa el POS. Hoy **no se pueden crear cajeros desde la app** (ver la guía, capítulo 3, sección 9).
- **Cliente**: compra en la tienda online.

Si un usuario que no es Manager entra al panel, la app lo manda al inicio. No es un error.

## 3. Casos comunes

### 3.1 Mercado Pago no está vinculado o no aparece la opción de tarjeta
Guía para mandarle al Manager: [capítulo 7: Mercado Pago](../guia-usuario/07-mercado-pago.md).

**Síntomas:** en el POS o en la tienda online no aparece "Tarjeta (Mercado Pago)", o al activar **Cobrar con tarjeta (Mercado Pago)** sale "Para cobrar con tarjeta, primero conectá tu cuenta de Mercado Pago o ingresá las credenciales a mano."

**Qué revisar** (con el Manager, en **Configuración** → **Mercado Pago**):
1. El estado dice **Configurado**. Si dice **No configurado**, que toque **Conectar cuenta Mercado Pago** o use **Ingresar credenciales manualmente**.
2. Si dice **Requiere reautorización**, que toque **Reautorizar cuenta Mercado Pago**.
3. Que **Cobrar con tarjeta (Mercado Pago)** esté activado y que haya tocado **Guardar**.
4. Si al volver de Mercado Pago vio "No se pudo conectar la cuenta de Mercado Pago.", que lo intente de nuevo en el mismo navegador.

La opción de tarjeta aparece solo si la tienda tiene credenciales válidas **y** el cobro con tarjeta activado. Si falla la consulta de configuración, la opción simplemente no aparece.

**Escalá** si con todo eso en orden la opción sigue sin aparecer.

### 3.2 El cliente pagó pero el pedido no figura como pagado
**Síntomas:** el pedido online sigue en **Pendiente de pago** aunque el cliente dice que pagó.

**Qué saber:** Mercado Pago avisa a la app con una notificación (webhook). La app la reintenta sola varias veces (hasta 10 intentos, con esperas crecientes de hasta 15 minutos). Si se agotan los intentos, queda como fallida y la tiene que reencolar ingeniería.

**Qué hacer:**
1. Pedí el número de pedido, la hora del pago y el número de pago de Mercado Pago.
2. Que el Manager confirme en su cuenta de Mercado Pago que el pago está **aprobado** y que el monto es igual al total del pedido. Si el monto no coincide, la app no lo acredita.
3. Si el pago está aprobado, esperá unos minutos y que actualice **Pedidos**.
4. Si el pago está aprobado y el pedido sigue pendiente, el Manager puede usar **Marcar como Pagado** después de verificarlo en Mercado Pago.
5. **Escalá** igual, con los datos del punto 1, para que ingeniería revise y reencole la notificación fallida.

### 3.3 No se puede cerrar o aprobar un turno de caja
**Síntoma:** en **Reconciliación**, al **Aprobar** o **Ajustar** sale "No podés reconciliar tu propio turno".

**Causa:** **Exigir aprobador independiente** viene **activado** por defecto. Con eso activado, nadie puede aprobar ni ajustar un turno que abrió él mismo.

**Qué hacer:** como hoy no se pueden crear otros usuarios, una tienda con un solo usuario (el Manager que usa el POS) tiene que desactivar **Exigir aprobador independiente** en **Configuración** y tocar **Guardar** para reconciliar sus turnos. Explicale que con eso pierde el control de que otra persona revise la caja.

No hace falta escalar, salvo que el mensaje aparezca con la opción desactivada.

### 3.4 La tienda online solo ofrece retiro en tienda
**Causa:** **Ventas con envío a domicilio** está desactivado en **Configuración**. Con eso desactivado, la tienda online solo ofrece **Retiro en tienda**.

**Qué hacer:** si el Manager quiere ofrecer envío, que lo active y toque **Guardar**.

### 3.5 Se anuló una venta con tarjeta y el cliente no recibió la devolución
**Causa:** anular una venta en **Ventas** devuelve el stock y, si fue en efectivo, lo registra en el turno, pero **no hace ningún reembolso en Mercado Pago**.

**Qué hacer:** el Manager tiene que devolver el pago desde su cuenta de Mercado Pago. TODO (Gonzalo): confirmar el procedimiento recomendado.

### 3.6 Pedidos que necesitan atención
En **Pedidos**, el botón **Necesita atención** muestra pedidos con una alerta. La app **no devuelve plata**: cada caso se resuelve en Mercado Pago y después se toca **Marcar como resuelto**.

| Etiqueta | Qué hacer |
|---|---|
| **Reembolso pendiente** | Pedido cancelado con pago aprobado: devolver el pago en Mercado Pago. |
| **Cobro duplicado** | El cliente pagó más de una vez: devolver el pago que sobra. |
| **En mediación** | Solo alerta: responder el reclamo desde la cuenta de Mercado Pago. |
| **Reembolso parcial** | Solo alerta (sigue Pagada). Al resolver, el encargado puede elegir líneas/cantidades a reponer; por defecto no se repone nada. Ver la [guía del encargado](../guia-usuario/03-guia-encargado.md#reembolsos-contracargos-y-el-estado-reembolsado). |
| **Reembolsado** / **Contracargo** | En un pedido Pagada: queda Reembolsado y el stock se repone solo una vez. En uno Completada: solo alerta. Ver la [guía del encargado](../guia-usuario/03-guia-encargado.md#reembolsos-contracargos-y-el-estado-reembolsado). |

Si al tocar **Marcar como resuelto** falla porque la alerta cambió, que actualice el pedido y lo intente de nuevo.

### 3.7 Otros mensajes del POS
- **"Sin conexión"** (en la barra de pedidos pendientes del POS): las actualizaciones de pedidos en vivo están pausadas ("Sin conexión con el servidor — las actualizaciones en vivo están pausadas"). No significa que el POS esté sin internet. Que recargue la página; si sigue igual, escalá.
- Errores de la impresora (WebUSB): ver la [guía del cajero](../guia-usuario/02-guia-cajero-pos.md). Chrome o Edge funcionan mejor.

## 4. Escalar a ingeniería
Si el caso no se resuelve con los pasos de arriba:
1. Abrí un **issue en GitHub** en `Arggon/ArggonStores` con las etiquetas `bug`, un `area:*` (`area:payments`, `area:manager`, `area:data`, `area:fiscal-arca` o `area:docs`) y una prioridad (`priority-critical`, `priority-high`, `priority-medium` o `priority-low`).
2. Título: qué pasa, en una línea (por ejemplo, "Pedido pagado sigue Pendiente de pago").
3. En el cuerpo poné: tienda (subdominio), rol, pantalla, mensaje exacto, número de pedido o recibo, número de pago de Mercado Pago, fecha y hora **con zona horaria**, y qué pasos de este playbook ya probaste.
4. **Sin datos personales** ni credenciales.
5. El equipo de producto lo revisa, lo prioriza y lo pasa al tablero de `ArggonManager/`.

Para problemas de seguridad, no abras un issue público: seguí [`SECURITY.md`](../../../SECURITY.md).
