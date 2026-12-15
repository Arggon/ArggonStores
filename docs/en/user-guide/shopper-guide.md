# Chapter 6: Shopper guide: find a store and buy online (draft)

> English mirror of `docs/es-AR/guia-usuario/06-guia-cliente-compras.md`. Based on `dev` (f31c9223). UI labels are quoted in Spanish as the app shows them. Items marked **TODO** are unconfirmed.

This guide is for people buying from an ArggonStores online store. Your account (sign-up, profile, addresses and **Mis pedidos**) is covered in a separate chapter (TODO).

## 1. Find a store or a product (`/marketplace`)
1. Go to `/marketplace`. At the top is the **Buscar tiendas o productos...** search box, and below it **Tiendas destacadas** (featured stores).
2. Type what you want and tap **Explorar tiendas** (or press Enter). The search page opens (`/marketplace/stores`) on the **Productos** tab; with no results you see "No se encontraron productos". With an empty search you see every store.
3. On the search page, pick a tab:
   - **Tiendas**: each store with its location. With no results you see "No se encontraron tiendas".
   - **Productos**: searches every store. Each product lists the stores that carry it, with price and stock, and a **Ver tienda** button.
4. Tapping a store takes you straight to its catalog. The store's detail page (`/marketplace/stores/{subdomain}/detail`) shows **Contacto** (phone and email, if the store added them) and an **Explorar productos** button.

> **One cart per store.** Each store has its own cart, and each order is from one store only. To buy from two stores, you check out twice, each with its own **Finalizar compra**. The homepage says "Elegí productos de varias tiendas en un solo carrito" (pick products from several stores in one cart); that text is being fixed.

## 2. Fill your cart (`/storefront/{subdomain}`)
1. In the catalog, search with **Buscar productos...** and filter by category (**Todas** or a category).
2. Tap **Agregar** on a product. For products sold by weight, choose the amount in **Seleccionar cantidad** and tap **Confirmar**. Out-of-stock products show **Agotado**.
3. Tap a product to see its detail page, with a quantity and **Agregar al carrito**. If all available stock is already in your cart you see "Ya está en tu carrito".
4. The cart (**Tu carrito**) lists each product, the **Subtotal** and the **Total**. You can change quantities or tap **Eliminar artículo**, then **Deshacer** to undo. On a phone, open it with **Ver carrito**.
5. You can buy as a guest or tap **Iniciá sesión** to sign in.

## 3. Complete the order: delivery or pickup
1. Tap **Finalizar compra**.
2. Under **Datos del pedido**, fill in **Nombre** and **Email** (required) and **Teléfono**.
3. Under **Entrega**, choose **Envío a domicilio** (home delivery) or **Retiro en tienda** (in-store pickup). If the store doesn't deliver, this choice isn't shown and the order is for pickup.
4. For **Envío a domicilio**, fill in **Dirección**, **Ciudad** and **Provincia** (required), plus **Dirección línea 2** and **Código postal** if you like. If you're signed in, you can pick a saved address or tick **Guardar esta dirección en mi perfil**.
5. Tick the international data transfer consent checkbox ("Consiento expresamente que mis datos personales se transfieran a...", linking to **Política de privacidad** at `/privacy`), when shown by the deployment (`Privacy:InternationalTransfer:Enabled` is on).
6. Tap **Confirmar pedido** (or **Cancelar** to go back to the cart).

If something is missing, the app tells you: "El nombre y email del cliente son requeridos.", "Para envío a domicilio necesitamos dirección, ciudad y provincia.", or "Tenés que consentir la transferencia de tus datos personales para confirmar el pedido.".

If the consent text changes while you have checkout open, the order is rejected and your cart stays intact with the message: "El texto del consentimiento para transferir tus datos personales cambió. Recargá la página, leelo de nuevo y volvé a marcar la casilla.". Reload the page, read the updated text, tick the checkbox again, and confirm the order.

TODO: delivery cost and times. The app doesn't calculate or show them; each store sets its own.

## 4. Pay
- **Envío a domicilio**: paid online with Mercado Pago.
- **Retiro en tienda**: under **Pago**, choose **Pagar online (Mercado Pago)** or **Efectivo al retirar** (cash at pickup).

After **Confirmar pedido** you see the **Pedido creado** screen with the order number (**Pedido**), **Total**, **Estado** and **Pago**:

| Case | What you see |
|---|---|
| Paying with Mercado Pago | "Tu pedido está en espera de pago." Tap **Pagar ahora** and the app takes you to Mercado Pago. |
| Cash at pickup | "¡Pedido confirmado!" You pay at the counter when you pick it up. |
| The store has online payment turned off | "Recibimos tu pedido." The seller contacts you to arrange payment and delivery. |
| The payment link couldn't be created | "La orden se creó pero hubo un error al generar el enlace de pago. Contactá al vendedor." |

After you pay, Mercado Pago doesn't send you back to the store. If you have an account, open **Mis pedidos** and the order to see how it went; as a guest there is currently no way back to the order status. TODO: the app doesn't tell Mercado Pago where to return ([#884](https://github.com/Arggon/ArggonStores/issues/884)).

On the order page (**Estado del pedido**):
- Payment approved: "Orden pagada. ¡Gracias!".
- Payment rejected or cancelled: "Pago fallido." ("Hubo un problema procesando tu pago. Por favor intentá de nuevo."). **Pagar ahora** isn't shown: to buy, place a new order.
- Payment pending, or Mercado Pago's notice hasn't arrived yet: you see "Tu pedido está en espera de pago." with **Pagar ahora**, but tapping it currently shows "Error inesperado al iniciar el pago.". TODO: known app bug ([#885](https://github.com/Arggon/ArggonStores/issues/885)).
- If the app can't find the order: "No encontramos este pedido", with **Volver a la tienda** and **Ver mis pedidos**. If you already paid, check your orders.

**Crear otro pedido** takes you back to the catalog.

**Withdrawal button.** The online store footer has the **BOTÓN DE ARREPENTIMIENTO** link, also reachable from the order detail under **Mis pedidos**. It only appears when the store has the feature switched on (`Storefront:WithdrawalRequestsEnabled`); without it the link is hidden and the endpoints return 404. When used, the app checks that the order is paid and within the withdrawal window; if eligible it issues a **claim code** to track the request, and the merchant sees it in their requests inbox.
