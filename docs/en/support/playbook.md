# Support playbook (draft)

> English mirror of [`docs/es-AR/soporte/playbook-soporte.md`](../../es-AR/soporte/playbook-soporte.md) (source of truth). Based on `dev` (70353abe). Items marked **TODO** need Gonzalo's confirmation. For day-to-day use, see the [user guide](../user-guide/README.md).

This playbook is for whoever answers questions from stores that use ArggonStores. Each case says what to ask, what to check and when to escalate to engineering.

TODO (Gonzalo): support channels, hours, response times and the production domain. Don't invent them; until they're confirmed, don't promise timelines.

## 1. Before you start: what to ask for
Always ask for:
- **Store**: name and subdomain.
- **Role** of the person writing: **Manager** (owner), **Cashier**, or an online store customer.
- **Screen** and the **exact message** (a screenshot helps).
- **Order number** or **receipt number**, if any.
- **Date and time with the time zone** (for example, "2026-10-23 21:10, Buenos Aires time").
- For card payments: the **Mercado Pago payment number**, if they have it.

**Don't ask for or copy personal data** (DNI, email, phone, address, card data, passwords or Mercado Pago credentials) into the ticket. If the customer sends it, don't paste it into the issue.

## 2. Roles
- **Manager**: uses the dashboard (`/inventory/...`) and the POS. Only the Manager configures the store, Mercado Pago, shifts and reports.
- **Cashier**: uses the POS. Today **Cashier accounts can't be created in the app** (see the user guide, Manager guide, section 9).
- **Customer**: buys in the online store.

If a non-Manager opens the dashboard, the app sends them to the home page. That isn't a bug.

## 3. Common cases

### 3.1 Mercado Pago isn't linked or the card option is missing
Guide to send the Manager: [chapter 7: Mercado Pago](../user-guide/mercado-pago.md).

**Symptoms:** "Tarjeta (Mercado Pago)" doesn't show in the POS or the online store, or turning on **Cobrar con tarjeta (Mercado Pago)** shows "Para cobrar con tarjeta, primero conectá tu cuenta de Mercado Pago o ingresá las credenciales a mano." (to take card payments, first link your Mercado Pago account or enter the credentials by hand).

**Check** (with the Manager, in **Configuración** → **Mercado Pago**):
1. The status says **Configurado**. If it says **No configurado**, have them tap **Conectar cuenta Mercado Pago** or use **Ingresar credenciales manualmente**.
2. If it says **Requiere reautorización**, have them tap **Reautorizar cuenta Mercado Pago**.
3. **Cobrar con tarjeta (Mercado Pago)** is on and they tapped **Guardar**.
4. If they saw "No se pudo conectar la cuenta de Mercado Pago." after coming back from Mercado Pago, have them try again in the same browser.

The card option shows only when the store has valid credentials **and** card payments turned on. If the config lookup fails, the option just doesn't show.

**Escalate** if everything above is in order and the option still doesn't show.

### 3.2 The customer paid but the order isn't marked as paid
**Symptom:** the online order stays **Pendiente de pago** although the customer says they paid.

**Background:** Mercado Pago notifies the app with a webhook. The app retries it on its own (up to 10 attempts, with growing waits of up to 15 minutes). When the attempts run out, it's marked failed and engineering has to requeue it.

**What to do:**
1. Ask for the order number, the payment time and the Mercado Pago payment number.
2. Have the Manager confirm in their Mercado Pago account that the payment is **approved** and the amount equals the order total. If the amount doesn't match, the app doesn't credit it.
3. If it's approved, wait a few minutes and have them refresh **Pedidos**.
4. If it's approved and the order is still pending, the Manager can use **Marcar como Pagado** after checking it in Mercado Pago.
5. **Escalate** anyway, with the data from step 1, so engineering can check and requeue the failed notification.

### 3.3 A cash shift can't be approved
**Symptom:** in **Reconciliación**, **Aprobar** or **Ajustar** shows "No podés reconciliar tu propio turno" (you can't reconcile your own shift).

**Cause:** **Exigir aprobador independiente** (require an independent approver) is **on** by default. While it's on, nobody can approve or adjust a shift they opened.

**What to do:** since other users can't be created yet, a one-user store (the Manager uses the POS) has to turn off **Exigir aprobador independiente** in **Configuración** and tap **Guardar** to reconcile their own shifts. Explain that this drops the check that someone else reviews the cash.

No need to escalate unless the message shows with the option off.

### 3.4 The online store only offers pickup
**Cause:** **Ventas con envío a domicilio** (home delivery sales) is off in **Configuración**. While it's off, the online store only offers **Retiro en tienda** (store pickup).

**What to do:** if the Manager wants delivery, have them turn it on and tap **Guardar**.

### 3.5 A card sale was voided and the customer didn't get a refund
**Cause:** voiding a sale in **Ventas** returns the stock and, for cash, records it in the shift, but it **doesn't refund anything in Mercado Pago**.

**What to do:** the Manager has to refund the payment from their Mercado Pago account. TODO (Gonzalo): confirm the recommended procedure.

### 3.6 Orders that need attention
In **Pedidos**, the **Necesita atención** button shows orders with a flag. The app **doesn't move money**: each case is resolved in Mercado Pago, then the Manager taps **Marcar como resuelto**.

| Label | What to do |
|---|---|
| **Reembolso pendiente** | Order cancelled with an approved payment: refund it in Mercado Pago. |
| **Cobro duplicado** | The customer paid more than once: refund the extra payment. |
| **En mediación** | Flag only: answer the claim from the Mercado Pago account. |
| **Reembolso parcial** | Flag only (status stays Paid). On resolve, the Manager can pick returned lines/quantities to restore; default is restore nothing. See the [manager guide](../user-guide/manager-guide.md#refunds-chargebacks-and-the-refunded-status). |
| **Reembolsado** / **Contracargo** | On a Pagada order: it becomes Reembolsado and stock is restored once automatically. On a Completada order: flag only. See the [manager guide](../user-guide/manager-guide.md#refunds-chargebacks-and-the-refunded-status). |

If **Marcar como resuelto** fails because the flag changed, have them refresh the order and try again.

### 3.7 Other POS messages
- **"Sin conexión"** (in the POS pending-orders sidebar): live order updates are paused ("Sin conexión con el servidor — las actualizaciones en vivo están pausadas"). It doesn't mean the POS is offline. Have them reload the page; if it persists, escalate.
- Printer (WebUSB) errors: see the [cashier guide](../user-guide/cashier-pos.md). Chrome or Edge work best.

## 4. Escalating to engineering
If the steps above don't solve it:
1. Open a **GitHub issue** in `Arggon/ArggonStores` with the labels `bug`, one `area:*` (`area:payments`, `area:manager`, `area:data`, `area:fiscal-arca` or `area:docs`) and a priority (`priority-critical`, `priority-high`, `priority-medium` or `priority-low`).
2. Title: what happens, in one line (for example, "Paid order stays Pendiente de pago").
3. In the body: store (subdomain), role, screen, exact message, order or receipt number, Mercado Pago payment number, date and time **with the time zone**, and which steps of this playbook you already tried.
4. **No personal data** or credentials.
5. The product team triages it, prioritizes it and moves it to the `ArggonManager/` board.

For security problems, don't open a public issue: follow [`SECURITY.md`](../../../SECURITY.md).
