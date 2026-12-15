# Chapter 9: New-store onboarding, from zero to selling (draft)

> English mirror of `docs/es-AR/guia-usuario/09-alta-de-tienda.md`. Based on `dev`. It's a checklist: each step links to the chapter with the details. Items marked **TODO** are still unconfirmed.

Follow the steps in order. When you're done, your store can sell at the counter and online.

## 1. Create your account and store
- [ ] Go to **Comenzá a vender** (`/marketplace/start-selling`) and tap **Crear mi tienda**.
- [ ] Fill in **Nombre de la tienda**, **Subdominio**, **Dirección**, **Teléfono**, **Email**, **CUIT**, **Usuario** and **Contraseña**.
- [ ] On the confirmation step, accept the **Acuerdo con el Comercio** (`/acuerdo`), the **Anexo A — Encargado de tratamiento (DPA / Ley 25.326)** (`/dpa`), and—when enabled by the deployment—the international data transfer consent checkbox (linking to `/privacy`), then submit. If the consent text changes while the page is open, reload the page, read it again, and tick the box again.
- [ ] The store is published right away and your account becomes the **Manager**.

Details and subdomain rules: [chapter 1, step 1](getting-started.md).

## 2. Sign in to the panel
- [ ] Sign in at `/login` with your username and password. As Manager you see the whole panel (`/inventory`).

Menu and navigation: [chapter 3, section 1](manager-guide.md).

## 3. Fill in your store details
- [ ] In **Mi tienda** (`/inventory/store-details`) check the name, address and subdomain, and add a **Mensaje del pie de página** if you want one.
- [ ] Fill in the **Datos fiscales del ticket** (**CUIT (11 dígitos)**, **Razón social**, **Condición frente al IVA**, **Ingresos Brutos** and **Inicio de actividades**).

Details: [chapter 3, section 7](manager-guide.md). The receipt is not an invoice: [chapter 5](receipt-not-invoice.md).

## 4. Configure the store
- [ ] In **Configuración** (`/inventory/store-settings`) pick the **Zona horaria de la tienda** (for Argentina, Buenos Aires).
- [ ] Decide whether to offer **Ventas con envío a domicilio** (if not, the online store offers pickup only).
- [ ] Check **Exigir aprobador independiente**: it's on by default. If you'll be the only user, read step 6.
- [ ] Tap **Guardar**.

Details: [chapter 3, section 8](manager-guide.md).

## 5. Add your first products and stock
- [ ] In **Inventario** (`/inventory/products`) create your categories first: every product needs one.
- [ ] Add each product with a name, a price above 0, a VAT rate and a category. Barcode, description and stock are optional.
- [ ] Check your store's stock and prices.

Details: [chapter 1, step 4](getting-started.md) and [chapter 3, sections 2 and 3](manager-guide.md). For now products are added one at a time.

## 6. Staff and roles
- The panel has two roles: **Manager** (the whole panel and the POS) and **Cajero** (cashier, POS).
- Today **you can't create cashiers or other users in the app**: the panel menu has no users section. Meanwhile, you as Manager use the POS.
- [ ] If you're the only user, turn off **Exigir aprobador independiente** in **Configuración**. Otherwise you can't approve your own cash closings ("No podés reconciliar tu propio turno").

Details: [chapter 1, cashiers](getting-started.md) and [chapter 3, sections 9 and 10](manager-guide.md). TODO: update when cashier creation exists.

## 7. Make your first POS sale
- [ ] Open the **POS** (`/pos`) and, in **Abrir turno de caja**, enter the **Monto inicial**.
- [ ] Add products (search or barcode), take payment in **Efectivo** (cash) and hand over the receipt.
- [ ] At the end of the day, close the shift and approve it in **Reconciliación** (`/inventory/cash-reconciliation`).

Details: [chapter 1, step 6](getting-started.md), [chapter 2](cashier-pos.md) and [chapter 3, section 10](manager-guide.md).

## 8. Link Mercado Pago (optional)
- [ ] In **Configuración**, **Mercado Pago** section, link your account.
- [ ] Turn on **Cobrar con tarjeta (Mercado Pago)** to take card payments at the POS and in the online store.

Details: [chapter 1, step 5](getting-started.md) and [chapter 3, section 8](manager-guide.md). The full Mercado Pago guide is [chapter 7](mercado-pago.md).

## 9. Share your online store
- [ ] Your online store is at `/storefront/{your-subdomain}` (`/marketplace/stores/{your-subdomain}` opens it too) and your marketplace page at `/marketplace/stores/{your-subdomain}/detail`.
- [ ] Place a test order to see what shoppers see.

Details: [chapter 1, step 7](getting-started.md). What shoppers see is [chapter 6](shopper-guide.md), and their account is [chapter 8](shopper-account.md). TODO: the production domain.

## Open items
- TODO: production domain for the store addresses.
- TODO: creating cashiers and other users.
- TODO: support channels for new merchants.
