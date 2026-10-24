# Chapter 7: Mercado Pago (draft)

> English mirror of `docs/es-AR/guia-usuario/07-mercado-pago.md`. Based on `dev` (f31c9223). UI labels are quoted in Spanish as the app shows them. Items marked **TODO** are unconfirmed.

This chapter is for the Manager. Everything is set up in **Configuración de la tienda** (`/inventory/store-settings`), **Mercado Pago** section ("Vinculá una cuenta de Mercado Pago para cobrar con tarjeta en el POS y la tienda en línea.").

## 1. Link your account
There are two ways.

**With your Mercado Pago account (recommended)**
1. Tap **Conectar cuenta Mercado Pago**. You go to Mercado Pago, authorize, and come back to ArggonStores.
2. On success you see "Cuenta de Mercado Pago conectada correctamente.". Otherwise, "No se pudo conectar la cuenta de Mercado Pago.".

The authorization link is single-use: it opens within 60 seconds, then you have 10 minutes to authorize on Mercado Pago, in the same browser. If you take too long, tap the button again. If it can't be created, you see "No se pudo generar el enlace de autorización.".

**With manual credentials**
1. Tap **Ingresar credenciales manualmente**. **Credenciales manuales** opens.
2. Paste the **Access Token** and **Public Key** from your Mercado Pago dashboard. To replace the credentials, fill in both fields together; leave them blank to keep the current ones.
3. Pick the **Modo**: **Sandbox (pruebas)** (testing) or **Producción** (live), or **(Sin cambio)**.
4. Tap **Guardar** at the bottom of the page (the **Credenciales manuales** box has no button of its own). If a field is missing you see "El Access Token es obligatorio para guardar credenciales manuales." or "La Public Key es obligatoria para guardar credenciales manuales.".

Use **Sandbox (pruebas)** only for testing; to take real payments, use **Producción**. TODO: link to Mercado Pago's official page on test and production credentials.

Once linked you see **Public Key** (masked), **Modo**, **Origen** (**OAuth (cuenta conectada)** or **Ingreso manual**) and **Última actualización**.

## 2. Linking status
TODO: payment statuses (pending, approved, rejected) from the seller side.

| Status | Meaning | What to do |
|---|---|---|
| **Configurado** | The account is linked. | Turn on **Cobrar con tarjeta (Mercado Pago)** if you haven't. |
| **No configurado** | No account is linked. | Tap **Conectar cuenta Mercado Pago** or use **Ingresar credenciales manualmente**. |
| **Requiere reautorización** | The OAuth link renews itself, but more than 180 days passed without a successful renewal. You see "La conexión con tu cuenta venció. Reautorizá la cuenta para que ArggonStores pueda renovar el acceso automáticamente." | Tap **Reautorizar cuenta Mercado Pago** and authorize again. |

## 3. Turn on card payments
1. With the status **Configurado**, turn on **Cobrar con tarjeta (Mercado Pago)**.
2. Tap **Guardar**. You see "Configuración guardada".

If you turn it on with no linked account, you see "Para cobrar con tarjeta, primero conectá tu cuenta de Mercado Pago o ingresá las credenciales a mano.".

## 4. What card payments look like
- **POS**: at checkout, **Tarjeta (Mercado Pago)** appears next to cash. The cashier enters the card in the Mercado Pago form. See the [cashier guide](cashier-pos.md).
- **Online store**: the shopper confirms the order and taps **Pagar ahora** to go to Mercado Pago. After paying, Mercado Pago doesn't send them back to the store (TODO: [#884](https://github.com/Arggon/ArggonStores/issues/884)). If the payment is rejected there's no retry: the shopper places a new order (TODO: [#885](https://github.com/Arggon/ArggonStores/issues/885)). For in-store pickup they choose between **Pagar online (Mercado Pago)** and **Efectivo al retirar** (cash at pickup); delivery is online payment only. If the payment link can't be created, the shopper sees "La orden se creó pero hubo un error al generar el enlace de pago. Contactá al vendedor.". With card payments off, the order is still created and the seller arranges payment with the shopper.

## 5. Pending
- TODO: what to do when a payment isn't credited (failed notifications and requeue). Depends on #837 and #845.
- TODO: Mercado Pago fees. Only with a link to Mercado Pago's official page.
- TODO: refunds and chargebacks (#847). The app doesn't move money: refunds are made from your Mercado Pago account. The exact procedure is still unconfirmed.
