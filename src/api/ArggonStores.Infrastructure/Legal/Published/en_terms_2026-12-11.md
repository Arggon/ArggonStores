# Merchant Agreement

> Version `2026-12-11`. In force since 11/12/2026 (America/Buenos_Aires).
>
> Annex: Annex A — Data processing terms (Ley 25.326 art. 25), published at `/dpa`.

Spanish is authoritative if this translation conflicts with `docs/es-AR/legal/acuerdo-con-el-comercio.md`.

## Parties

1. **ArggonStores** (the "Platform"): the point-of-sale, online storefront and marketplace platform operated by the holder of the platform CUIT.
   - **CUIT holder:** a natural person registered as a sole trader in the simplified tax regime (monotributista). **Full name:** **Gonzalo Matias Argañaraz**.
   - **CUIT:** **20-37956533-7**.
   - **Legal domicile:** **Manuel Mujica Lainez 1293, piso 1, La Calera (CP 5151), Córdoba**.
   - **Signature:** the CUIT holder, in their own name.
   - **Support channel:** `/contact` and `hola@arggonstores.com`, Monday to Friday from 9:00 to 18:00 (Argentina time).

2. **The Merchant** ("El Comercio"): the store that signs up on the Platform and accepts this Agreement and its Annex A.
   - The Merchant's tax and contact details (CUIT, legal name, VAT status, address, email) are those the Merchant enters under **Mi tienda**. The Platform does not complete or assume them.

---

## 1. Subject matter and documents

This Agreement governs the Merchant's use of the Platform: point of sale, store management, online storefront and marketplace listing.

The use of the Platform hosted at `arggonstores.com` is free of charge. ArggonStores charges no price, fee or commission for that use and takes no part in the price of the goods the Merchant sells. If ArggonStores offers a paid service in the future, it will be optional: no new charge applies without the Merchant's express acceptance.

**Document map.** (a) this **Merchant Agreement** (Merchant Terms) is the document the Merchant accepts at sign-up; (b) the **Marketplace Terms** at `/terms` govern marketplace use by buyers and complete this relationship insofar as they do not conflict with this Agreement; (c) **Annex A (DPA)** at `/dpa` governs personal-data processing and prevails on that subject; (d) the **Privacy Policy** at `/privacy` describes the Platform's processing as controller.

---

## 2. Role of the Platform

2.1. ArggonStores connects buyers with stores. The contract of sale for goods is concluded **between the buyer and the Merchant**. ArggonStores is not the seller of those goods.

2.2. Buyer payments for the Merchant's goods settle in the Merchant's **Mercado Pago** account, which the Merchant links. **ArggonStores does not custody, collect or settle the proceeds of those sales** and does not intermediate in the payment.

2.3. The Merchant is solely responsible for: (a) the legality of the goods it offers and their description, price, stock and delivery; (b) issuing its own tax invoices and meeting its tax obligations; (c) serving its customers and answering their withdrawal, return or claims requests (Ley 24.240).

2.4. **Seller identification data (Res. SC 270/2020).** To list its store on the marketplace and to register it with the official cloud, the Merchant must complete its name or legal name, CUIT, address and contact email under Mi tienda. That data is shown to buyers before the purchase. The Merchant declares that it is accurate and undertakes to keep it up to date.

---

## 3. Account and permitted use

3.1. The Merchant is responsible for the use of its account and of its staff accounts, and for the accuracy of the data it enters.

3.2. The Merchant must not use the Platform for unlawful purposes, to offer prohibited goods, to interfere with its operation or to attempt to access other stores' data.

3.3. Third-party services the Merchant links (for example, its Mercado Pago account) are also governed by that third party's terms.

---

## 4. Personal data — roles (Ley 25.326)

| Dataset | Controller | Processor |
|---|---|---|
| Merchant point-of-sale / customer list (name; optional ID; email; phone; notes) | Merchant | ArggonStores |
| Online-order buyer fields (name, email, phone, shipping address, notes) | Merchant | ArggonStores |
| Point-of-sale sale ↔ customer association | Merchant | ArggonStores |
| Marketplace shopper account (email, name, phone, credentials) and account addresses | ArggonStores | — |
| Store staff / management accounts | ArggonStores | — |

Details on instructions, security, sub-processors, retention and end of processing are in Annex A (`/dpa`).

---

## 5. Merchant electronic invoicing (ARCA) — delegated model

5.1. When fiscal-authority integration is active, **the Merchant is the issuer**. ArggonStores acts only as technical Representante under the Merchant's ARCA Administrador de Relaciones delegation.

5.2. The Merchant may **revoke** that delegation at any time. ArggonStores will stop issuing once revocation is detected.

5.3. **ArggonStores does not custody the Merchant's private keys** (platform model; Platform-owned certificate).

5.4. Until that integration is available, the point-of-sale ticket **is not a fiscal invoice** (see the user guide on tickets and invoices).

---

## 6. Acceptance

6.1. The Merchant accepts this Agreement and Annex A actively at sign-up (checkbox + version + timestamp).

6.2. Acceptance is recorded immutably with the version and digital fingerprint (SHA-256) of the accepted text, the language, the role of the accepter, the checkbox-label version, and the server date and time. Whoever accepts this Agreement and Annex A on behalf of the Merchant declares that they have sufficient authority to bind the Merchant.

---

## 7. Term and termination

7.1. This Agreement applies from acceptance while the Merchant keeps an account, and afterwards for the retention periods of Annex A.

7.2. The Merchant may stop using the Platform at any time, at no cost, and ask for its account to be cancelled and its data deleted by writing to `hola@arggonstores.com`. Before asking for cancellation, it can export its store data (clause 9).

7.3. ArggonStores may suspend or cancel an account on well-founded signs of fraud, unlawful use or material breach of this Agreement. Except in an emergency (fraud, security, order of an authority), it will first notify the Merchant through the channels of clause 14, stating the reason and giving a reasonable term to respond.

---

## 8. Availability and support

8.1. ArggonStores strives to keep the Platform available but does not guarantee uninterrupted availability: there may be interruptions for maintenance, failures or causes outside the Platform.

8.2. Support is provided through `hola@arggonstores.com` and `/contact`, Monday to Friday from 9:00 to 18:00 (Argentina time).

---

## 9. Data export

The Merchant can export its store's operational data in CSV or JSON format from the management panel, at any time and at no cost. Where applicable to that store, the file includes: store data and its non-secret settings; catalog and prices; store customers; online orders and items; point-of-sale sales and items; payment metadata (amounts, status and operation identifiers, with no card data); stock movements; cash-shift records; and store staff (without passwords). It includes no secrets or credentials.

---

## 10. Intellectual property and trademarks

10.1. The Platform, its software, its design and its trademarks belong to their owner. The ArggonStores software is distributed under the GNU Affero General Public License, version 3, or alternatively under the ArggonStores Commercial License, as detailed in `LICENSE` and `COMMERCIAL-LICENSE.md`. Using the service grants no license over the ArggonStores trademarks; offering the platform as a white-label product requires a commercial license.

10.2. The Merchant keeps ownership of its data, catalog, images and trademarks, and authorizes ArggonStores to use them only to provide the service: to show its store and products on its online storefront and, when the store is listed on the marketplace, in that listing.

---

## 11. Marketplace listing and network of instances

11.1. When the Merchant's store is listed on the marketplace, the Platform shows its **public data**: name, address, phone, contact email, CUIT, opening hours, logo, location and the address of its online storefront, together with its **public catalog** (products, prices and stock). No buyer data and no data of the Merchant's customers are shown or sent.

11.2. If the Merchant uses a self-hosted instance, that data is sent to the official cloud only when the Merchant turns it on from the instance's settings.

11.3. To remove its store from the marketplace or from the network of instances, the Merchant can write to `hola@arggonstores.com`.

---

## 12. Liability

12.1. ArggonStores is not liable for the content the Merchant enters, nor for the acts of third parties outside the Platform (for example, outages of ARCA or Mercado Pago).

12.2. The Platform is offered free of charge. Each party answers for the damage it causes the other through its own wilful misconduct or negligence, as provided by law. Nothing in this Agreement limits liability where the law does not allow it, in particular under Ley 25.326 and consumer rights.

---

## 13. Governing law and venue

The laws of the Argentine Republic apply. For disputes that do not fall under Ley 24.240, the parties submit to the ordinary courts of the Province of Córdoba, seated in the city of Córdoba. Non-waivable consumer rights and the jurisdiction the law gives the consumer remain unaffected.

---

## 14. Changes and notices

14.1. ArggonStores may amend this Agreement and Annex A for legal, technical or product changes. It will publish the new version and notify material changes by a prominent in-app notice and, when email sending is available, by email to the registered address.

14.2. Material changes require acceptance of the new version at sign-up or on sign-in; if the Merchant does not accept, it may stop using the Platform and ask for cancellation at no cost. Non-material changes take effect upon publication.

14.3. The Merchant must keep its contact email address up to date. Contractual notices are sent to that address and, while email sending is not available, also by a prominent in-app notice.

---

## Annex

- Annex A — Data processing terms (Ley 25.326 art. 25): `/dpa`
