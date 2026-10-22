# Getting started with ArggonStores (draft)

> Draft based on `dev` (commit 864d69e6, 2026-10-22). Items marked **TODO** are unverified.

## What is ArggonStores?
A platform for Argentine shops with three parts:
- **Store manager** (`/inventory/...`): products, stock, prices, customers, orders, reports, cash shifts, store settings.
- **Point of sale (POS)** (`/pos`): counter sales, card payments via Mercado Pago, barcode lookup.
- **Online storefront and marketplace** (`https://<dominio-de-produccion>/storefront/{subdomain}`, `https://<dominio-de-produccion>/marketplace`): customers buy online and search products across stores.

## Roles
| Role | Can do (per code) |
|---|---|
| **Manager** | Everything: products, prices, stock, customers, reports, dashboard, settings, approve/adjust cash shifts, void sales. |
| **Cashier** | Open/close own cash shift, cash pay-in/pay-out, sell, look up customers, view and update online order status. |
| **Customer** | Storefront account: profile, addresses, order history, pay for orders. |

## 1. Create your store
Go to `/marketplace/start-selling` → `/marketplace/create-store`. The registering user becomes **Manager**. TODO: subdomain rules, manual approval?

## 2. Configure the store
In **Store settings** (`/inventory/store-settings`), link Mercado Pago (OAuth), then enable card payments. TODO: other fields.

## 3. Add products
`/inventory/products`: categories and products (barcode, price, stock). Price changes are kept in a history.

## 4. Sell at the counter (POS)
Open `/pos`, **start your cash shift**, search or scan, optionally attach a customer, take cash or card, **end the shift**. The Manager approves or adjusts it in `/inventory/cash-reconciliation`.

## 5. Handle online orders
Online orders show up live in `/inventory/orders`; update their status there.

## 6. Track your numbers
Dashboard (`/inventory`) and Reports (`/inventory/reports`), Managers only. TODO: report contents.

## Taxes
Global taxes switch (`Features:Taxes:Enabled`). TODO: production value and receipt impact.

## Help
TODO: support channel (SUPPORT.md still has placeholders). See also `/help`.
