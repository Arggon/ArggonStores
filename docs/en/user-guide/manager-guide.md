# Chapter 3: Manager guide (draft)

> English mirror of `docs/es-AR/guia-usuario/03-guia-encargado.md` (the source of truth). Based on `dev` (0bfdf10d). UI labels are quoted in Spanish as the app shows them. Items marked **TODO** are unverified.

This guide is for the store owner or manager (the **Manager** role). It covers day-to-day work in the admin panel after Chapter 1, plus cash shifts and reports. The whole panel (`/inventory/...`) is Manager-only. Other roles are sent back to the home page.

## 1. Panel and navigation
The sidebar, in order:

| Menu | Screen | Path |
|---|---|---|
| **Panel** | Inventory dashboard | `/inventory` |
| **Inventario** | Products and stock | `/inventory/products` |
| **Pedidos** | Online orders | `/inventory/orders` |
| **Ventas** | Sales history | `/inventory/sales-history` |
| **Caja** | Cash shifts | `/inventory/cash-shifts` |
| **Reconciliación** | Cash reconciliation | `/inventory/cash-reconciliation` |
| **Mi tienda** | Store details | `/inventory/store-details` |
| **Configuración** | Store settings | `/inventory/store-settings` |
| **Clientes** | Customers | `/inventory/customers` |
| **Reportes** | Reports | `/inventory/reports` |

The header also has **Ver POS** (opens the POS), **Ver tienda online** and **Cerrar sesión** (log out).

On small screens or with large text, the sidebar is hidden. Open it with the **Menú de navegación** button. It closes when you pick an item or press Escape.

## 2. Products and categories (Inventario menu)
### Categories
Every product needs a category. Tap **Gestionar categorías**, type in **Nueva categoría...** and tap **Agregar**. You can also edit or delete categories there.

### Adding products
1. Tap **Agregar producto** to open the **Catálogo global de productos** (global catalog).
2. Search by name or barcode, select the products you sell and tap **Agregar seleccionados**.
3. If a product isn't in the catalog, tap **¿Producto no encontrado? Agregar nuevo** and fill in:
   - **Código de barras** (barcode, optional);
   - name (required);
   - **Descripción** (optional);
   - price (greater than 0, with a decimal point, for example 10.5);
   - **Tasa de impuesto (%)**: a percentage, for example 21 = 21%, between 0% and 100%;
   - **Tipo de unidad**: **Unidad** (unit) or **Peso** (weight);
   - **Categoría** (required).

### Search, edit and delete
- Search with **Buscar por nombre o código...** and filter with **Todas las categorías**.
- The table shows **Producto**, **Código**, **Precio**, **Stock** and **Estado** (**Activo** or **Inactivo**).
- The pencil (**Editar producto**) opens the form. Tap **Guardar cambios** to save. **Eliminar producto** is also there and asks for confirmation ("Eliminarás este producto permanentemente de tu registro de inventario").
- A warning icon on a product means its tax rate is invalid. Edit the product to fix it.

## 3. Your store's stock and prices
In the **Inventario** table:
- Tap the **price** to open **Editar precio**, then tap **Guardar**. This is your store's price. The catalog base price can't be edited in the product form, so use this instead.
- Tap the **stock** to open **Editar stock**, then tap **Guardar**.

Stock is shown in red when it is below 10.

TODO: the app has no price-history screen. Update this if one is added.

## 4. Customers
In **Clientes** (`/inventory/customers`):
- **Nuevo cliente**: fill in **Nombre y apellido** (name, required), **DNI o CUIT**, **Email**, **Teléfono** and **Notas**, then tap **Guardar**.
- Search by name, DNI/CUIT, email or phone.
- Each row has **Historial de compras** (purchase history), **Editar** and **Eliminar**. Deleting a customer doesn't delete their orders.

**Compras** and **Total gastado** add up POS sales assigned to the customer and paid online orders placed with the same email. Sales to Consumidor Final aren't linked to anyone. The history shows the last 50 purchases.

These are the customers a cashier can pick in the POS (cashiers can't create them).

## 5. Online orders
**Pedidos** (`/inventory/orders`) lists your online store orders.

**Statuses:** **Pendiente de pago**, **Pagada**, **Completada** and **Anulada**. Filter with **Todos los estados**. The app sets **Reembolsado** after a full refund or chargeback (see below).

**Actions on each order:**
- **Pendiente de pago**: **Marcar como Pagado**.
- **Pagada**: **Completar** (for example, once the customer picked it up or you delivered it).
- **Cancelar**, unless the order is already cancelled or refunded.

Tap an order to see **Detalles del pedido**: customer info, shipping details and items.

### Orders that need attention
The **Necesita atención** button filters orders with an alert. The number is the store-wide count, not the page count. When you open one, a banner says what happened and what to do:

| Label | Banner | What to do |
|---|---|---|
| **Reembolso pendiente** | "Pedido cancelado con pago aprobado: reembolsalo en Mercado Pago." | Refund the payment in Mercado Pago. |
| **Cobro duplicado** | "Cobro duplicado: el cliente pagó más de una vez. Reembolsá el pago que sobra en Mercado Pago." | Refund the extra payment in Mercado Pago. |
| **En mediación** | "Pago en mediación en Mercado Pago: respondé el reclamo desde tu cuenta de Mercado Pago." | Answer the dispute in Mercado Pago. |
| **Reembolso parcial** | "Reembolso parcial en Mercado Pago: si te devolvieron mercadería, elegí qué reponer al marcar como resuelto. Si no elegís nada, se resuelve la alerta sin tocar el stock." | When you mark it resolved, pick the returned lines and quantities to restore. Leave everything at 0 to clear the alert without changing stock. |
| **Reembolsado** | "Pago reembolsado en Mercado Pago. El pedido quedó como Reembolsado." | Information only. See [Refunds and chargebacks](#refunds-chargebacks-and-the-refunded-status). |
| **Contracargo** | "Contracargo: el cliente desconoció el pago en Mercado Pago. El pedido quedó como Reembolsado." | Information only. See [Refunds and chargebacks](#refunds-chargebacks-and-the-refunded-status). |

The banner lists the **Pagos en Mercado Pago** with their numbers. The app **doesn't refund money**. You refund from your own Mercado Pago account. Once it's handled, tap **Marcar como resuelto** ("Pedido marcado como resuelto"). If the alert changed while you were viewing it, refresh the order and try again.

### Refunds, chargebacks and the Refunded status
The app learns about refunds, chargebacks and mediations from Mercado Pago's notifications. **It doesn't move money on its own**: refunds are done by you (or settled by Mercado Pago) in your Mercado Pago account.

| What happened in Mercado Pago | What the app does |
|---|---|
| Full refund or chargeback of a **Pagada** order | The order becomes **Reembolsado**, stock is restored **automatically, once**, and the **Reembolsado** or **Contracargo** alert appears. If the order had a recorded sale, that sale is voided. |
| Full refund or chargeback of a **Completada** order | Only the alert appears and the refunded amount is recorded. Status and stock don't change: you decide what to do with returned goods. |
| Order paid twice (**Cobro duplicado**) and one payment is refunded | The **Reembolsado** alert replaces **Cobro duplicado**, so the "Cobro duplicado" label is no longer shown. The order stays **Pagada** because the other payment covers it, and stock doesn't change. |
| **Anulada** order with **Reembolso pendiente**, then refunded | The app records the refund on the payment and the **Reembolso pendiente** alert resolves itself. Stock doesn't change (it was restored on cancel). |
| **Reembolso parcial** (partial refund) | Alert only (status stays Paid). When resolving, you pick which returned lines/quantities to restore; the default is restore nothing. A later full refund restores only what is still outstanding. |
| **En mediación** (in mediation) | Alert only. Status and stock don't change. |

> **Watch the alert text:** the **Reembolsado** and **Contracargo** alerts currently always say "El pedido quedó como Reembolsado." ("The order is now Refunded"), even for **Completada** and double-charge orders, which don't become **Reembolsado**. This is a known copy bug. Check the order's **Estado**: if it's still **Pagada** or **Completada**, ignore that sentence.

A **Reembolsado** order shows the **Motivo** (**Reembolso** or **Contracargo**) and one of these texts:

- "Stock repuesto automáticamente el … (movimiento de entrada en Inventario)." (stock restored automatically): the stock came back on its own as an inbound movement. The movement shows in **Panel → Movimientos recientes**. Nothing to do.
- "El stock de este pedido no se repuso." (stock wasn't restored): check and fix it by hand in **Inventario**. TODO: the movement note (refund or chargeback, plus the Mercado Pago payment number) is saved, but the app doesn't show it today.

To clear any of these alerts, review the case and tap **Marcar como resuelto**.

### Alert history
An order that had alerts shows a **Historial de alertas** section in its details: each time an alert was raised or resolved, in order. Each line shows:

- **Alerta:** (raised) or **Resuelta:** (resolved), the alert label (for example **Cobro duplicado**) and the date and time;
- **· Pago N.º …**: the Mercado Pago payment number, when the alert has one;
- **· por …**: who marked it resolved. If it resolved on its own (for example, when a cancelled order's refund is recorded), no name appears.

Only the **Manager** role sees the payment number and who resolved it; other staff see the line without them. Up to the latest 200 entries are shown. If the section fails to load you see "No se pudo cargar el historial de alertas."; refresh the order.

> The history uses the same labels as the table above, so the note on the **Reembolsado**/**Contracargo** text applies here too (#864).

## 6. Sales history and voids
**Ventas** (`/inventory/sales-history`) lists POS sales.
- Filter with **Desde:** and **Hasta:**, and search by receipt or cashier.
- The top shows **Ingresos totales**, **Transacciones** and **Venta promedio**, compared with the previous period.
- The table shows **Recibo**, **Cajero**, **Estado** (**Completada** or **Anulada**), **Método de pago**, **Total** and **Fecha**.
- Tap a sale to see the **Detalle de venta** with items, subtotal, taxes, total and, for cash, the cash received and change.
- **Reimprimir recibo**: the printer icon.

**Voiding a sale:** tap **Anular** (or **Anular venta** in the detail view) and confirm "¿Querés anular esta venta?". When you void a sale:
- the sale is marked **Anulada** and its stock goes back to inventory;
- for a cash sale, the void is recorded in the cash shift.

Voiding doesn't refund anything in Mercado Pago. For a card sale, refund the payment from your Mercado Pago account. TODO: confirm the recommended procedure.

## 7. Store details (Mi tienda menu)
**Detalles de la tienda** (`/inventory/store-details`) lets you edit:
- **Nombre de la tienda**, **Dirección (opcional)** and **Subdominio**;
- **Mensaje del pie de página**: the footer message on the online store. Leave it empty to show none;
- **Datos fiscales del ticket** (receipt tax details): **CUIT (11 dígitos)**, **Razón social**, **Condición frente al IVA**, **Ingresos Brutos (n.º o condición)** and **Inicio de actividades**.

Tap **Guardar**. The receipt still says **DOCUMENTO NO VÁLIDO COMO FACTURA** (not a valid invoice). TODO: update once electronic invoicing (ARCA) exists.

## 8. Store settings
> For Mercado Pago (linking, statuses and card payments), see [chapter 7](mercado-pago.md).

In **Configuración de la tienda** (`/inventory/store-settings`):
- **Exigir aprobador independiente**: on by default. While it's on, nobody can approve or adjust their own cash-shift close (see section 10).
- **Ventas con envío a domicilio**: when off, the online store offers in-store pickup only.
- **Zona horaria de la tienda**: used for shift closes and displayed times. **Sin configurar (usar zona del navegador)** uses your browser's time zone.
- **Mercado Pago**: status **Configurado**, **No configurado** or **Requiere reautorización**. Link the account with **Conectar cuenta Mercado Pago** (or **Reautorizar cuenta Mercado Pago**), or use **Ingresar credenciales manualmente** (**Access Token**, **Public Key** and **Modo**: **Sandbox (pruebas)** or **Producción**). Turn on **Cobrar con tarjeta (Mercado Pago)** to offer "Tarjeta (Mercado Pago)" in the POS and online store.

Tap **Guardar** to apply the changes.

## 9. Users
Today **cashiers and other users can't be created in the app**. The Manager who registered the store can use the POS (**Ver POS**). TODO: update once cashier creation exists.

## 10. Cash shifts
### How a shift works
1. The cashier opens a shift in the POS with an opening amount.
2. Cash sales, pay-ins, pay-outs and voids are recorded during the shift.
3. At close, the cashier declares the counted cash. The shift is then **Pendiente** (pending reconciliation).

### Shift history (Caja menu)
**Turnos de caja** (`/inventory/cash-shifts`): filter with **Desde:** and **Hasta:**. The list shows **Cajero**, **Apertura**, **Cierre**, **Monto inicial**, **Esperado**, **Final**, **Diferencia** and **Estado** (**Abierto** or **Cerrado**).

**Ver reporte** opens the **Reporte de turno**: opening, close (or "En curso" if the shift is still open), **Transacciones**, **Ventas en efectivo**, **Ingresos (Pay In)**, **Retiros (Pay Out)**, **Anulaciones (Void)**, **Balance esperado**, **Balance final declarado** and **Diferencia**.

### Cash reconciliation (Reconciliación menu)
**Reconciliación de caja** (`/inventory/cash-reconciliation`) lists **Pendiente** closes with **Saldo esperado**, **Declarado** and **Diferencia**.
- **Aprobar**: confirm with **Sí** ("¿Aprobar este cierre?"). You'll see "Cierre aprobado".
- **Ajustar**: opens **Ajustar cierre de caja**. Enter the **Nuevo saldo de cierre** (0 or more, with a decimal point) and an optional **Nota (opcional)**, then tap **Ajustar cierre**. You'll see "Cierre ajustado".

When nothing is pending: "No hay cierres pendientes de reconciliación".

### Independent approver
With **Exigir aprobador independiente** on, trying to approve or adjust a shift you opened yourself fails with **"No podés reconciliar tu propio turno"**. Other users can't be created yet (section 9). So if you're the only user and you run the POS yourself, you have to turn this setting off to reconcile your own shifts. TODO: revisit once cashier creation exists.

### Time zone and closes
Shift dates and times are shown in the store's time zone (section 8).

## 11. Dashboard
**Panel de inventario** (`/inventory`), "Resumen de tu stock y movimientos":
- **Total SKU**, **Valor del inventario** (inventory value) and **Rotación** (turnover);
- **Alertas críticas de stock**: **Sin stock** and **Stock bajo** (current stock against the minimum), each with a **Reabastecer** (restock) link to the product;
- **Stock por categoría** (chart);
- **Movimientos recientes**: **Producto**, **Tipo**, **Cantidad**, **Usuario** and **Fecha**.

## 12. Reports
**Reportes** (`/inventory/reports`): sales, cash and stock for the period you choose.
- Period: **Hoy**, **7 días** or **30 días**, or pick **Desde** and **Hasta**. The default is the last 7 days. The range can be up to 366 days.
- Totals: **Ventas totales**, **Cantidad de ventas**, **Ticket promedio** and **Efectivo / tarjeta** (cash / card).
- **Ventas por día**: a chart of sales per day in the period.
- **Productos más vendidos**: **Producto**, **Cantidad** and **Facturado** (revenue).
- **Stock**: **Productos activos**, **Sin stock** and **Stock bajo**, plus the products below their minimum (**Stock** and **Mínimo**). This is current stock and doesn't depend on the period.
- **Turnos de caja**: the period's shifts with **Cajero**, **Apertura**, **Cierre**, **Esperado**, **Contado** and **Diferencia**.

An invalid range shows "No pudimos armar el reporte" with the reason (for example, "Revisá el rango de fechas.").

The totals, the chart and the top products count only **completed** POS sales. They exclude voided sales and online store orders.
