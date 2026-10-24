# Getting started for shop owners (draft)

> English mirror of `docs/es-AR/guia-usuario/01-primeros-pasos-duenio.md` (the source of truth). Based on `dev` (d37fc450). Items marked **TODO** are unverified.

## 1. Register your store
1. Go to **Comenzá a vender** (`/marketplace/start-selling`), then **Crear tienda** (`/marketplace/create-store`).
2. Fill in:
   - store name;
   - **subdomain**: letters, digits and hyphens (uppercase is converted to lowercase automatically), no hyphen at either end, 1 to 63 characters (2-character subdomains are rejected), and unique;
   - address, phone, email, username and password.
3. The store goes live right away, with no approval step. Your account becomes **Manager**, and you land on the store's public marketplace page.

## 2. Log in
Go to `/login`. Managers can use the whole panel (`/inventory`).

> At large text sizes (for example, 200%), the side menu turns into a slide-out menu. Open it with **Menú de navegación**.

## 3. Configure the store
In **Configuración de la tienda** (`/inventory/store-settings`):
- **Independent approver**: nobody approves or adjusts their own cash-shift closing.
- **Home delivery**: when off, checkout offers in-store pickup only.
- **Time zone**: used for cash-shift closings and displayed times. Defaults to the browser's time zone.
- **Mercado Pago**: see step 5.

## 4. Add products
Create categories first. Each product **requires**:
- a name;
- a price above 0;
- a tax rate (0.21 = 21%);
- an existing category.

Barcode, description and stock are optional. Price changes are kept in a history. There is no bulk import.

## 5. Link Mercado Pago
> Full details are in [chapter 7: Mercado Pago](mercado-pago.md).

1. In settings, link your account; you authorize it on Mercado Pago. The authorization link is single-use: it opens within 60 seconds, then you have 10 minutes to authorize on Mercado Pago, and it must be completed in the same browser that started it, so if it lapses, start again from the button.
2. Then turn on **Cobrar con tarjeta (Mercado Pago)**.

The link renews automatically. If renewal keeps failing for more than 180 days, settings show a **Requiere reautorización** badge and a banner. Use **Reautorizar cuenta Mercado Pago** to authorize again.

## 6. First POS sale
1. Open `/pos`.
2. In **Abrir turno de caja**, enter the **Monto inicial**.
3. Search or scan products, optionally attach a customer, and take cash or card.
4. Give the customer a receipt:
   - **Imprimir recibo térmico** prints to a USB thermal printer from the browser (WebUSB), with **Reintentar** on error;
   - **Descargar PDF** downloads a PDF;
   - you can reprint from **Historial de ventas** and from **Pedidos online**;
   - there is no email or WhatsApp sending.
5. Close the shift, then approve or adjust it in **Reconciliación de caja** (menu item **Reconciliación**, `/inventory/cash-reconciliation`).

TODO: which browsers support USB printing.

## 7. Share your storefront
- Storefront: `https://<production-domain>/storefront/{your-subdomain}`
- Marketplace page: `https://<production-domain>/marketplace/stores/{your-subdomain}`

TODO: real domain.

## Cashiers
The Cashier role exists, but **there is no way to create cashiers** in the app yet. The only staff users are:
- the Manager who registered the store;
- one initial user configured at installation, created only on an empty database.

Managers can run the POS in the meantime. TODO: document cashier creation once it exists.
