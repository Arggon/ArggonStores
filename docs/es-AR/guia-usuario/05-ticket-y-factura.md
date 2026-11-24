# Capítulo 5: El ticket no es una factura (borrador)

> Basado en el código de `dev`. Lo marcado **TODO** falta confirmar. **Esto no es asesoramiento legal ni impositivo: consultá con tu contador** qué comprobantes tenés que emitir.

## Qué es el ticket del POS
Cada recibo que da el POS, tanto el impreso en la impresora térmica como el PDF, lleva la leyenda **DOCUMENTO NO VÁLIDO COMO FACTURA**. Sirve como constancia de la venta para tu cliente, pero **no es un comprobante fiscal**.

Arriba del recibo aparecen los datos de tu tienda que hayas cargado en **Mi tienda**: razón social (solo si es distinta del nombre de la tienda), domicilio, teléfono, CUIT, Ingresos Brutos, condición frente al IVA e inicio de actividades. La app solo imprime los datos que cargaste y no inventa ninguno. Que el CUIT aparezca en el recibo no lo convierte en una factura. El código QR que trae el recibo en PDF solo identifica la tienda y el número de recibo: no es el QR fiscal de ARCA.

## ArggonStores todavía no emite facturas electrónicas
Hoy la app no emite facturas electrónicas ni se conecta con ARCA. TODO: actualizar este capítulo cuando exista la integración con ARCA.

## Cómo facturar mientras tanto
Desde el 1 de noviembre de 2026, como regla general, todas tus ventas en el país tienen que estar respaldadas por un comprobante electrónico o por un controlador fiscal, seas responsable inscripto, exento o monotributista (incluido el monotributo social y el promovido), según la RG 5893/2026. Si no estás alcanzado por el IVA, la obligación de emitir comprobantes electrónicos empieza el 1 de marzo de 2027. Hasta el 28/2/2027, quienes no estén alcanzados por el IVA deben seguir emitiendo con la modalidad anterior (RG 100); la modalidad excepcional rige desde el 1/3/2027, según la RG 5893/2026. El ticket del POS no reemplaza ese comprobante.

Usá las herramientas oficiales de ARCA. Según ARCA, algunas opciones son:
- **Comprobantes en línea**: un servicio con clave fiscal para emitir facturas, notas de crédito y notas de débito, entre otros comprobantes.
- **Facturador Móvil**: la aplicación de ARCA para generar comprobantes electrónicos. Consultá en el sitio de ARCA en qué dispositivos está disponible.
- Para monotributistas, ARCA también menciona el **Facturador** y el controlador fiscal.

Los comprobantes que emitís desde Comprobantes en línea o Facturador Móvil ya incluyen el código QR que exige ARCA (RG 4892/2020); no tenés que agregarlo vos.

Si sos monotributista y todavía no tenés un punto de venta para factura electrónica, ARCA te habilita uno en Comprobantes en línea (opción "Factura en línea - Monotributo"), asociado a tu domicilio fiscal.

Si vendés a un consumidor final por $10.000.000 o más, el comprobante debe identificar al comprador (CUIT, CUIL, CDI o DNI), según la RG 5700/2025. Confirmá con tu contador los datos que corresponden en tu caso.

Qué comprobante te corresponde y cómo darlo de alta (por ejemplo, el punto de venta) depende de tu situación. Seguí las guías de ARCA y consultá con tu contador.

Fuentes oficiales:
- [Factura electrónica, ARCA](https://www.arca.gob.ar/fe/)
- [Facturación: ayuda sobre el monotributo, ARCA](https://www.arca.gob.ar/monotributo/ayuda/facturacion.asp)
- [Facturador Móvil, ARCA](https://www.arca.gob.ar/facturadormovil/)
- [Factura electrónica: nuevos obligados, ARCA](https://servicioscf.arca.gob.ar/publico/sitio/contenido/novedad/ver.aspx?id=5881)

Normativa (para consulta, no es asesoramiento; revisada el 28 de octubre de 2026):
- [RG 5893/2026: amplía la obligación de emitir comprobantes electrónicos desde el 1/11/2026 (Boletín Oficial)](https://www.boletinoficial.gob.ar/detalleAviso/primera/346598/20260831)
- [RG 4291/2018: régimen de emisión de comprobantes electrónicos (Boletín Oficial)](https://www.boletinoficial.gob.ar/detalleAviso/primera/189308/20180803)
- [RG 4892/2020: código QR en comprobantes electrónicos (Boletín Oficial)](https://www.boletinoficial.gob.ar/detalleAviso/primera/239173/20201224)
- [RG 5700/2025: identificación del consumidor final (Boletín Oficial)](https://www.boletinoficial.gob.ar/detalleAviso/primera/326006/20250527)
