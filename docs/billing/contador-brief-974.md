# Brief para el contador — Factura C de suscripciones ArggonStores (#974)

**Para:** Contador matriculado (Argentina)  
**De:** Gonzalo (ArggonStores)  
**Fecha:** 3 de noviembre de 2026  
**Asunto:** Confirmaciones fiscales antes de emitir Factura C / NC por cuotas de suscripción SaaS

---

Hola,

Te escribo para pedirte confirmación formal (por escrito) sobre el esquema con el que ArggonStores va a facturar las **cuotas de suscripción** que cobran los dueños de tienda a la plataforma. Emisor previsto: **mi CUIT monotributo** (persona humana); tipo de comprobante por ahora: **Factura C**. Más adelante puede pasar a SAS y Factura A/B; el diseño ya lo deja configurable.

Necesitamos tu OK **antes de emitir en producción**. Mientras tanto seguimos construyendo contra fakes / homologación.

Referencias internas (por si las querés ver): diseño `design-974-subscription-arca-invoicing` §12; normativa citada RG 4291, RG 1415, RG 4892/2020, RG 4540/2019, RG 5893/2026.

---

## A. Preguntas abiertas del diseño (§12 — Contador)

Por favor confirmá o corregí cada punto:

1. **Retención del archivo fiscal**  
   ¿Está bien retener CAE + QR + XML/respuesta ARCA + DocTipo/DocNro del receptor durante **10 años** desde el cierre del ejercicio fiscal (`RetainUntil = FYE + 10`)? Si el plazo o el cómputo es otro, indicá la base normativa.

2. **CbteTipo y receptor (Factura C / WSFEv1)**  
   Para Factura C de servicios a monotributista emisor: ¿`CbteTipo` **11** (Factura C) y NC **13** son los correctos en WSFEv1 hoy?  
   ¿Qué valores de `CondicionIVAReceptorId` / campos de receptor debemos mandar cuando el comprador es monotributista, RI, o consumidor final (DNI)?

3. **Mapeo de importes (Imp*) y Concepto**  
   Confirmá el mapeo previsto:  
   - `Concepto = 2` (servicios) con `FchServDesde` / `FchServHasta` = período del ciclo facturado.  
   - `ImpNeto` / `ImpIVA` / `ImpOpEx` / `ImpTrib` / `ImpTotal` para Factura C (sin discriminación de IVA).  
   - **Sin percepciones** en la Factura C que emitimos (`ImpTrib = 0`), salvo que indiques un régimen concreto.  
   - `FchVtoPago`: ¿qué criterio usamos?

4. **Ventana de `CbteFch`**  
   Tomamos `CbteFch` (y la fecha del QR) = **fecha de aprobación del cobro / ciclo pago verificado**, no la fecha de liquidación de Mercado Pago.  
   ¿Cuál es la ventana permitida de `CbteFch` para este CUIT/WSFE (a menudo se cita ≈ ±10 días; **no lo tenemos verificado**)?  
   Si el worker se atrasa y nos salimos de la ventana: ¿alertamos a ops y **no** sustituimos por la fecha de liquidación? ¿OK?

5. **Rechazo (R) y reutilización de número**  
   Ante un R de ARCA, el diseño libera el `CbteNro` (lo deja null) y el próximo allocate usa `FECompUltimoAutorizado + 1`.  
   ¿Eso coincide con la práctica ARCA (sin inventar “agujeros” de numeración)?

6. **Retenciones/percepciones sobre payouts de Mercado Pago**  
   IIBB / SIRTAC / otras sobre lo que **recibimos** de MP: ¿confirmás que van solo al **ledger/recon** de `SubscriptionCharge` y **no** como `ImpTrib` en la Factura C al comercio?

7. **Tope monotributo H/K (P3)**  
   ¿Querés que dejemos un tripwire de categoría H vs K ahora, o lo postergamos?

8. **Puntos de venta separados**  
   Confirmá que debemos registrar **dos** puntos de venta distintos: uno para **Comprobantes en línea** (manual) y otro para **WSFE/RECE**, y que al pasar de Manual → Wsfe **no** seguimos la numeración del ptoVta manual.

9. **Sign-off de producción**  
   ¿Podés firmar (mail o PDF) el OK de contador matriculado sobre este esquema **antes** del primer comprobante real en prod?

---

## B. Notas de crédito — timing RG 4540/2019

Normativa que estamos siguiendo (provisional): RG 4540/2019 arts. 2–3 — solo el emisor original; mismo receptor; asociar factura(s) con `CbtesAsoc`; emitir dentro de **15 días corridos** del hecho/situación que motiva la NC.

Necesitamos tu confirmación explícita sobre:

1. **Cómputo de los 15 días corridos**  
   ¿Desde qué hito corre el plazo en cada caso?  
   - reembolso total o parcial de una cuota ya facturada;  
   - arrepentimiento (Disp. 954/2025 / Ley 24.240) cuando ya hubo Factura C;  
   - chargeback / disputa MP ganada por el comercio o por el pagador;  
   - baja de suscripción con nota de crédito del período no gozado (si aplica).

2. **NCs parciales múltiples**  
   ¿Se pueden emitir varias NC parciales contra la misma Factura C mientras no se exceda el saldo? ¿Hay tope de cantidad o de plazo adicional?

3. **Asociación WSFEv1**  
   ¿Alcanza con `CbtesAsoc` (`Tipo`, `PtoVta`, `Nro`) por cada factura asociada, tal como lo plantean los manuales RG 4540 + RG 4291?

4. **Fuera de plazo**  
   Si nos pasamos de los 15 días: ¿qué corresponde (NC igual con observación, otro comprobante, solo ajuste interno, etc.)? No queremos improvisar.

5. **Sign-off**  
   Pedimos el mismo OK escrito para el camino de NC antes de usarlo en prod.

---

## C. Contexto operativo (para que no te sorprendan los tiempos)

- Fase 1: modo **Comprobantes en línea** (manual) hasta tener cert WSAA + ptoVta WSFE en **homologación**.  
- Después: flip a emisión automatizada (RECE/WSFE) con evidencia de smoke en homologación.  
- Homologación (cert + CUIT de prueba): la está armando DevOps ahora.  
- Emisión **prod** queda gated a: tu sign-off + abogado matriculado + OK mío.  
- Mientras tanto el equipo sigue con fakes y schema/worker/PDF.

---

## D. Cómo responder

Ideal: un mail (o PDF) punto por punto (A1–A9 y B1–B5), con “OK / corregir: …” y la cita normativa cuando corrijas algo. Si preferís una call corta y después el escrito, también sirve — pero el escrito lo necesitamos sí o sí para el gate de prod.

Gracias,
Gonzalo
