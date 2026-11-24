# Chapter 5: The receipt is not an invoice (draft)

> Based on the `dev` code. Items marked **TODO** still need confirmation. **This isn't legal or tax advice: check with your accountant** about which comprobantes you must issue.

## What the POS receipt is
Every POS receipt, both the thermal printout and the PDF, carries the legend **DOCUMENTO NO VÁLIDO COMO FACTURA** ("not valid as an invoice"). It records the sale for your customer, but **it isn't a fiscal comprobante**.

The top of the receipt shows whatever store details you entered in **Mi tienda**: legal name (only when it differs from the store name), address, phone, CUIT, Ingresos Brutos, VAT status and start of activities. The app prints only the details you entered and never makes any up. Showing your CUIT on the receipt doesn't make it an invoice. The QR code on the PDF receipt only identifies the store and the receipt number: it isn't ARCA's fiscal QR.

## ArggonStores doesn't issue electronic invoices yet
Today the app doesn't issue electronic invoices and doesn't connect to ARCA. TODO: update this chapter once ARCA integration ships.

## How to invoice meanwhile
From November 1, 2026, as a general rule, every sale you make in Argentina must be backed by an electronic comprobante or a fiscal controller, whether you're a responsable inscripto, exento or monotributista (including monotributo social and promovido), under RG 5893/2026. If you're not subject to VAT ("no alcanzado"), the electronic comprobante requirement starts March 1, 2027. Until February 28, 2027, taxpayers not subject to VAT must keep issuing under the previous regime (RG 100); the exceptional regime applies from March 1, 2027 under RG 5893/2026. The POS receipt doesn't replace that comprobante.

Use ARCA's own tools. According to ARCA, the options include:
- **Comprobantes en línea**: a clave fiscal service that issues invoices, credit notes and debit notes, among other comprobantes.
- **Facturador Móvil**: ARCA's app for generating electronic comprobantes. Check ARCA's site for which devices it supports.
- For monotributistas, ARCA also lists the **Facturador** and fiscal controllers.

Comprobantes issued through Comprobantes en línea or Facturador Móvil already include the QR code ARCA requires (RG 4892/2020); you don't add it yourself.

If you're a monotributista and don't have a point of sale for electronic invoicing yet, ARCA enables one for you in Comprobantes en línea (option "Factura en línea - Monotributo"), tied to your fiscal address.

For sales to a final consumer of ARS 10,000,000 or more, the comprobante must identify the buyer (CUIT, CUIL, CDI or DNI) under RG 5700/2025. Check with your accountant which details apply to you.

Which comprobante you need and how to set it up (for example, the point of sale) depends on your situation. Follow ARCA's guides and check with your accountant.

Official sources (in Spanish):
- [Factura electrónica, ARCA](https://www.arca.gob.ar/fe/)
- [Facturación: ayuda sobre el monotributo, ARCA](https://www.arca.gob.ar/monotributo/ayuda/facturacion.asp)
- [Facturador Móvil, ARCA](https://www.arca.gob.ar/facturadormovil/)
- [Factura electrónica: nuevos obligados, ARCA](https://servicioscf.arca.gob.ar/publico/sitio/contenido/novedad/ver.aspx?id=5881)

Regulations (for reference, not advice; in Spanish; reviewed October 28, 2026):
- [RG 5893/2026: wider electronic comprobante requirement from Nov 1, 2026 (Boletín Oficial)](https://www.boletinoficial.gob.ar/detalleAviso/primera/346598/20260831)
- [RG 4291/2018: electronic comprobantes regime (Boletín Oficial)](https://www.boletinoficial.gob.ar/detalleAviso/primera/189308/20180803)
- [RG 4892/2020: QR code on electronic comprobantes (Boletín Oficial)](https://www.boletinoficial.gob.ar/detalleAviso/primera/239173/20201224)
- [RG 5700/2025: final consumer identification (Boletín Oficial)](https://www.boletinoficial.gob.ar/detalleAviso/primera/326006/20250527)
