# Capítulo 4: Preguntas frecuentes (borrador)

> Basado en el código de `dev` (64a5c2af) y en los capítulos 1 a 3. Lo marcado **TODO** falta confirmar.

Estas preguntas son para el dueño o encargado de la tienda y para sus cajeros. Las dudas de los compradores de la tienda online están en el **Centro de ayuda** de la app (`/help`).

### ¿Por qué no veo Reportes?
**Reportes** está en el panel (`/inventory/...`), que es solo para el rol **Manager**. Si entrás con otro rol, la app te manda al inicio. Ver el [capítulo 3, sección 12](03-guia-encargado.md#12-reportes).

### ¿Por qué no me deja aprobar mi propio cierre?
Porque **Exigir aprobador independiente** viene activado. Con esa opción, nadie puede aprobar ni ajustar un turno que abrió él mismo, y la app responde "No podés reconciliar tu propio turno".

Hoy no se pueden crear cajeros desde la app, así que si sos el único usuario y usás el POS vos mismo, desactivá **Exigir aprobador independiente** en **Configuración** y tocá **Guardar**. Ver el [capítulo 3, sección 10](03-guia-encargado.md#10-turnos-de-caja).

### No aparece "Tarjeta (Mercado Pago)" al cobrar
La opción aparece solo si tu tienda tiene Mercado Pago **Configurado** y **Cobrar con tarjeta (Mercado Pago)** está activado. En **Configuración** → **Mercado Pago**:
1. Si dice **No configurado**, tocá **Conectar cuenta Mercado Pago** o usá **Ingresar credenciales manualmente**.
2. Si dice **Requiere reautorización**, tocá **Reautorizar cuenta Mercado Pago**.
3. Activá **Cobrar con tarjeta (Mercado Pago)** y tocá **Guardar**.

Si querés activarla sin cuenta vinculada, vas a ver "Para cobrar con tarjeta, primero conectá tu cuenta de Mercado Pago o ingresá las credenciales a mano."

### Mi tienda online solo ofrece retiro
Tenés desactivado **Ventas con envío a domicilio** en **Configuración**. Con eso desactivado, la tienda online solo ofrece **Retiro en tienda**. Activalo y tocá **Guardar**.

### Uso letra grande y el menú se esconde: ¿es un error?
No, es a propósito. Cuando la pantalla es chica o usás letra grande, el menú lateral se esconde para dejar lugar al contenido. Abrilo con el botón **Menú de navegación**. Se cierra solo al elegir una opción, al tocar el fondo oscuro detrás del menú o con la tecla Escape.

### ¿El ticket del POS sirve como factura?
No. Lleva la leyenda **DOCUMENTO NO VÁLIDO COMO FACTURA** y la app todavía no emite facturas electrónicas. Mirá el [capítulo 5](05-ticket-y-factura.md).

### Otras consultas
TODO: completar con consultas reales de soporte cuando haya datos. Mientras tanto, mirá el [playbook de soporte](../soporte/playbook-soporte.md) y [SUPPORT.md](../../../SUPPORT.md).
