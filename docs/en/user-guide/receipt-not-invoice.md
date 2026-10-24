# Chapter 5: The receipt is not an invoice (draft)

> Based on the `dev` code. Items marked **TODO** still need confirmation. **This isn't legal or tax advice: check with your accountant** about which comprobantes you must issue.

## What the POS receipt is
Every POS receipt, both the thermal printout and the PDF, carries the legend **DOCUMENTO NO VÁLIDO COMO FACTURA** ("not valid as an invoice"). It records the sale for your customer, but **it isn't a fiscal comprobante**.

The top of the receipt shows whatever store details you entered in **Mi tienda**: legal name, address, phone, CUIT, Ingresos Brutos, VAT status and start of activities. The app prints only the details you entered and never makes any up. Showing your CUIT on the receipt doesn't make it an invoice.

## ArggonStores doesn't issue electronic invoices yet
Today the app doesn't issue electronic invoices and doesn't connect to ARCA. TODO: update this chapter once ARCA integration ships.

## How to invoice meanwhile
Use ARCA's own tools. According to ARCA, the options include:
- **Comprobantes en línea**: a clave fiscal service that issues invoices, credit notes and debit notes, among other comprobantes.
- **Facturador Móvil**: ARCA's app for generating electronic comprobantes. It's Android only.
- For monotributistas, ARCA also lists the **Facturador** and fiscal controllers.

Which comprobante you need and how to set it up (for example, the point of sale) depends on your situation. Follow ARCA's guides and check with your accountant.

Official sources (in Spanish):
- [Factura electrónica, ARCA](https://www.arca.gob.ar/fe/)
- [Facturación: ayuda sobre el monotributo, ARCA](https://www.arca.gob.ar/monotributo/ayuda/facturacion.asp)
- [Facturador Móvil, ARCA](https://www.arca.gob.ar/facturadormovil/)

TODO (Legal): review this text and confirm whether specific regulations should be cited.
