# Chapter 4: FAQ (draft)

> English mirror of `docs/es-AR/guia-usuario/04-preguntas-frecuentes.md` (source of truth). Based on `dev` (64a5c2af) and chapters 1 to 3. Items marked **TODO** need confirmation. UI labels are quoted in Spanish as the app shows them.

These questions are for store owners, managers and their cashiers. Online store buyers' questions are in the app's **Centro de ayuda** (help center, `/help`).

### Why can't I see Reportes (reports)?
**Reportes** is in the dashboard (`/inventory/...`), which is for the **Manager** role only. If you sign in with another role, the app sends you to the home page. See the [Manager guide, section 12](manager-guide.md#12-reports).

### Why can't I approve my own shift close?
Because **Exigir aprobador independiente** (require an independent approver) is on by default. While it's on, nobody can approve or adjust a shift they opened, and the app says "No podés reconciliar tu propio turno" (you can't reconcile your own shift).

Cashier accounts can't be created in the app yet, so if you're the only user and you use the POS yourself, turn off **Exigir aprobador independiente** in **Configuración** and tap **Guardar**. See the [Manager guide, section 10](manager-guide.md#10-cash-shifts).

### "Tarjeta (Mercado Pago)" doesn't show at checkout
The option shows only when your store's Mercado Pago status is **Configurado** and **Cobrar con tarjeta (Mercado Pago)** is on. In **Configuración** → **Mercado Pago**:
1. If it says **No configurado**, tap **Conectar cuenta Mercado Pago** or use **Ingresar credenciales manualmente**.
2. If it says **Requiere reautorización**, tap **Reautorizar cuenta Mercado Pago**.
3. Turn on **Cobrar con tarjeta (Mercado Pago)** and tap **Guardar**.

If you turn it on without a linked account, you'll see "Para cobrar con tarjeta, primero conectá tu cuenta de Mercado Pago o ingresá las credenciales a mano." (to take card payments, first link your Mercado Pago account or enter the credentials by hand).

### My online store only offers pickup
**Ventas con envío a domicilio** (home delivery sales) is off in **Configuración**. While it's off, the online store only offers **Retiro en tienda** (store pickup). Turn it on and tap **Guardar**.

### I use large text and the menu hides: is that a bug?
No, it's on purpose. On small screens or with large text, the side menu hides to make room for the content. Open it with the **Menú de navegación** button. It closes when you pick an option, tap the dark backdrop behind it, or press Escape.

### Does the POS receipt count as an invoice?
No. It carries the legend **DOCUMENTO NO VÁLIDO COMO FACTURA**, and the app doesn't issue electronic invoices yet. See [chapter 5](receipt-not-invoice.md).

### Other questions
TODO: add real support questions once there's data. Meanwhile, see the [support playbook](../support/playbook.md) and [SUPPORT.md](../../../SUPPORT.md).
