# Chapter 8: Shopper guide: your account (draft)

> English mirror of `docs/es-AR/guia-usuario/08-guia-cliente-cuenta.md`. Based on `dev` (67f8c7f2). UI labels are quoted in Spanish as the app shows them. Items marked **TODO** are unconfirmed.

An account saves your details and addresses and shows your orders from every store. It's optional: you can also buy as a guest (see the [shopper guide, chapter 6](shopper-guide.md)).

## 1. Create your account (`/account/register`)
1. On **Iniciar sesión**, tap **Registrate**, or go to `/account/register`.
2. Under **Crear cuenta**, fill in **Nombre completo**, **Email**, **Teléfono (opcional)**, **Contraseña** and **Confirmar contraseña**. The password needs "Mínimo 8 caracteres, con al menos una letra y un dígito." (at least 8 characters, with a letter and a digit).
3. Tick the international data transfer consent checkbox (starting with "Consiento expresamente que mis datos personales se transfieran a...", with a link to **Política de privacidad** at `/privacy`). This checkbox only appears when the deployment transfers personal data abroad (`Privacy:InternationalTransfer:Enabled` is on).
4. Tap **Crear cuenta**. You land on **Mi perfil**.

Possible messages: "El nombre completo es obligatorio.", "Ingresá un email válido.", "Las contraseñas no coinciden.", and "Tenés que consentir la transferencia de tus datos personales para crear la cuenta.".

If the consent text changes while you have `/account/register` open, submitting sends the previous version and fails with: "El texto del consentimiento para transferir tus datos personales cambió. Recargá la página, leelo de nuevo y volvé a marcar la casilla.". Reload the page, read the new text, tick the box again, and submit.

## 2. Sign in (`/login`)
1. Go to `/login` (the old `/account/login` address redirects there) or tap **Iniciá sesión** in a store's cart.
2. Fill in **Usuario o email** and **Contraseña** and tap **Iniciar sesión**. If they don't match you see "Usuario, email o contraseña inválidos".
3. If you're already signed in you see "Ya iniciaste sesión." with links to your profile and orders.

If you open an account page without a session, you see **Iniciá sesión** ("Necesitás una cuenta para ver esta página.").

TODO: password recovery. The app has no option for it.

## 3. Your profile (`/account/profile`)
On **Mi perfil**:
- **Datos personales**: change **Nombre completo** and **Teléfono** and tap **Guardar cambios** ("Perfil actualizado.").
- **Cambiar contraseña**: fill in **Contraseña actual** and **Nueva contraseña** and tap **Actualizar contraseña**. You see "Contraseña actualizada. Las demás sesiones fueron cerradas." (your other sessions were signed out).

## 4. Your addresses
On **Mi perfil**, **Direcciones guardadas** section:
1. Under **Agregar dirección**, fill in **Etiqueta** (for example, Casa), **Dirección**, **Ciudad** and **Estado / provincia**, plus **Dirección línea 2** and **Código postal** if you like. You can tick **Usar como dirección predeterminada**.
2. Tap **Agregar dirección**.
3. On each address you can tap **Predeterminar**, **Editar** or **Eliminar**. The default one shows **Predeterminada**.

You can also save an address at checkout with **Guardar esta dirección en mi perfil**, and pick a saved one there.

## 5. My orders (`/account/orders`)
**Mis pedidos** is "Tu historial en todas las tiendas." (your history across all stores). Each row shows the order number (**Pedido**), store, date, status and total. Tap **Cargar más** to load more. With no orders you see "Todavía no tenés pedidos. ¡Explorá las tiendas del marketplace!".

Tap an order for its detail: products, **Subtotal**, **Impuestos**, **Total**, **Entrega** (**Envío a domicilio** or **Retiro en tienda**) and **Pago** (**Tarjeta (Mercado Pago)** or **Efectivo al retirar**).

- Card order awaiting payment: **Pagar ahora** appears ("Te vamos a redirigir a Mercado Pago para completar el pago."). If it fails you see "No se pudo iniciar el pago del pedido.". TODO: confirm whether the payment retry bug also applies here ([#885](https://github.com/Arggon/ArggonStores/issues/885)).
- Cash order awaiting payment: "Este pedido se paga en efectivo al retirar. Te esperamos en la tienda para completarlo.".
- If the order isn't yours or the link is incomplete: "No encontramos este pedido.".

### What each status means
| Status | Meaning |
|---|---|
| **Pendiente de pago** | The store hasn't received payment yet. |
| **Pagada** | Payment went through and the store is preparing the order. |
| **Completada** | The store delivered the order or you picked it up. |
| **Anulada** | The store cancelled it, or the time to pay ran out. |
| **Fallida** | The payment was rejected. Place a new order (#885). |
| **Reembolsado** | The payment was fully refunded or charged back. |

TODO: the **Borrador** status exists in the code, but it's unconfirmed when a shopper sees it.

## 6. Export your data or delete your account

At the bottom of **Mi perfil** there are two sections:

- **Exportar mis datos**: downloads a file with your data (account, addresses and orders). If it fails, you see "No pudimos descargar tus datos. Intentá de nuevo.".
- **Eliminar mi cuenta**: asks you to confirm your password and, after tapping **Eliminar mi cuenta definitivamente**, permanently deletes the account. If it fails, you see "No pudimos eliminar la cuenta. Intentá de nuevo.".
