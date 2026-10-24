# Chapter 2: Cashier POS guide (draft)

> English mirror of `docs/es-AR/guia-usuario/02-guia-cajero-pos.md` (the source of truth). Based on `dev` (66261f3d). UI labels are quoted in Spanish as the app shows them. Items marked **TODO** are unverified.

The POS is at `https://<production-domain>/pos`.

> **Cashier accounts:** the Cashier role exists, but **cashiers can't be created in the app yet**. The only staff users are the Manager who registered the store and one initial user configured at installation (only on an empty database). Managers can run the POS in the meantime. TODO: update once cashier creation exists.

## 1. Open the cash shift
You can't sell without an open shift; the POS shows **Abrí tu turno para empezar**.
1. Open **Abrir turno de caja**.
2. Enter the **Monto inicial** (opening cash, for example 20000). Use a decimal point, for example 10.5.
3. Optionally add **Notas (opcional)**.
4. Tap **Abrir turno**.

The header shows **Turno abierto** or **Sin turno abierto**. The **Turno de caja** menu can also open a shift.

## 2. Sell
- **Search or scan** in **Buscar productos** ("Escaneá un código o buscá por nombre..."). If you scan too fast, "Escaneo omitido" means you should rescan that item. Then tap **Agregar al carrito**; the available stock (**Disponible**) is shown.
- **Customer:** the default is **Consumidor Final**. Tap **Elegir** (or **Cambiar** if one is already selected) and search by name, DNI or phone (at least 2 characters). **Volver a consumidor final** removes the customer. Search shows up to 8 results. Cashiers **can't create customers** from the POS; a Manager adds them with **Nuevo cliente** in `https://<production-domain>/inventory/customers`.
- **Vista previa** shows the receipt before payment, marked "SOLO VISTA PREVIA — VENTA NO REGISTRADA".

## 3. Take payment
Tap **PAGAR AHORA** to open **Seleccioná el método de pago**:
- **Efectivo** (cash): enter **Efectivo recibido** (cash received) and the POS shows **Cambio** (change), or "Insuficiente" if it isn't enough. Tap **Completar venta**.
- **Tarjeta (Mercado Pago)**: shown only when the Manager has linked Mercado Pago and enabled card payments in store settings. It takes credit or debit cards, in 1 to 12 installments (cuotas). The brands and installment plans shown depend on Mercado Pago and the store's account.

## 4. Receipts
- **Imprimir recibo térmico** prints to a USB thermal printer from the browser (WebUSB). If it fails, tap **Reintentar**.
- **Descargar PDF** downloads a PDF.
- **Nueva venta** starts the next sale.
- **Reprinting:** use **Imprimir recibo** in **Pedidos online**, or **Reimprimir recibo** in **Historial de ventas** (`https://<production-domain>/inventory/sales-history`, Managers only).
- There is no email or WhatsApp sending.

> **The receipt is not an invoice.** Today the printed and PDF receipts carry the legend **DOCUMENTO NO VÁLIDO COMO FACTURA** ("not valid as an invoice"). The app doesn't issue electronic invoices yet. TODO: update once electronic invoicing (ARCA) exists. How to invoice meanwhile: [chapter 5](receipt-not-invoice.md).

There is no supported-printer list. If the browser lacks WebUSB, you'll see **WebUSB no soportado**. If no printer is found, you'll see **No se encontró una impresora térmica compatible**. Practical tip (not a guarantee): use desktop Chrome or Edge.

## 5. Cash pay-ins and pay-outs
From the **Turno de caja** menu:
- **Ingreso** (pay-in): enter **Monto** and **Notas**, then tap **Ingresar**.
- **Retiro** (pay-out): enter **Monto** and **Notas**, then tap **Retirar**.

Both are recorded in the shift and counted at closing.

## 6. Pending online orders
The **Pedidos online** panel lists pending online orders and updates live. The connection status reads:
- **En vivo**: live;
- **Reconectando**: retrying on its own, updates may be delayed;
- **Sin conexión**: live updates are paused; reload the page. If it persists, tell your manager so they can report it to support.

**Ver detalle** shows the customer, email, total, status and products. The buttons follow the payment status:
- **Pagar** when payment is pending;
- **Entregar** and **Imprimir recibo** when the order is paid;
- **Cancelar** always. Cancelling a paid order voids the sale and restores stock.

Every action asks for confirmation.

## 7. Close the shift
1. In the **Turno de caja** menu, tap **Corte de caja**. **Cierre de turno** shows the opening cash, cash sales, pay-ins (**Ingresos**), pay-outs (**Retiros**), voids (**Anulaciones**) and the expected cash (**Efectivo esperado**).
2. Count the drawer and enter **Efectivo declarado** (declared cash). The POS shows the difference (**Diferencia**).
3. Tap **Confirmar cierre**. A Manager then reviews it in **Reconciliación de caja** (menu item **Reconciliación**).

## 8. Manager-only actions
- Voiding a sale (**Anular venta**).
- Approving (**Aprobar**) or adjusting (**Ajustar**) a shift closing in **Reconciliación de caja** (menu item **Reconciliación**, `https://<production-domain>/inventory/cash-reconciliation`).
- With **Exigir aprobador independiente** on, nobody can approve or adjust their own closing.
- Shifts, reports, dashboard, customers and settings.

## 9. Troubleshooting
| Problem | What to do |
|---|---|
| "Abrí tu turno para empezar" | Open a shift (section 1). |
| "No se pudo cargar el turno" | Tap **Reintentar**. An open shift is still recorded. |
| "Ingresá un monto válido" | Use a decimal point (10.5) and no thousands separator. |
| No **Tarjeta (Mercado Pago)** option | The Manager must link Mercado Pago and enable card payments. |
| **WebUSB no soportado** | Use desktop Chrome or Edge, or **Descargar PDF**. |
| **No se encontró una impresora térmica compatible** or print fails | Check the USB connection, tap **Reintentar**, or use **Descargar PDF**. |
| Orders show **Sin conexión** | Live order updates are paused. Reload the page. If it persists, tell your manager so they can report it to support. |
| "Escaneo omitido" | Rescan the item. |
