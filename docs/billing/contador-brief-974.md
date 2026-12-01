# Brief para el contador — Factura C de suscripciones ArggonStores (#974)

> **Estado (ADR-0017, 2026-12-01):** las suscripciones mensuales a comercios quedaron **desactivadas** (`Billing:SubscriptionsEnabled = false`): la nube oficial es gratuita para comercios adheridos y no se factura cuota SaaS a tiendas. Este brief se conserva como **referencia histórica y base para la facturación B2B a distribuidores/marcas** (que reutiliza el mismo dominio de facturación y las mismas preguntas fiscales). Las confirmaciones del contador siguen pendientes y serán necesarias antes de emitir cualquier comprobante en producción.

**Para:** Contador matriculado (Argentina)  
**De:** Gonzalo (ArggonStores)  
**Fecha:** 3 de noviembre de 2026  
**Asunto:** Confirmaciones fiscales antes de emitir Factura C / NC por cuotas de suscripción SaaS

---

Hola,

Te escribo para pedirte confirmación formal (por escrito) sobre el esquema con el que ArggonStores va a facturar las **cuotas de suscripción que la plataforma cobra a los dueños de tienda**. Emisor previsto: **mi CUIT monotributo** (persona humana); tipo de comprobante por ahora: **Factura C**. Más adelante puede pasar a SAS y Factura A/B; el diseño ya lo deja configurable.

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
   Mapeo previsto `[ASSUMPTION]` (a confirmar por vos; no queremos armar un split de IVA 21% sobre Factura C):  
   - `Concepto = 2` (servicios) con `FchServDesde` / `FchServHasta` = período del ciclo facturado.  
   - `ImpTotal` = `ImpNeto` = fee de la banda / `AmountArs` del ciclo (monto final de la cuota SaaS).  
   - `ImpIVA` = **0**; **sin** array `AlicIva`.  
   - `ImpTotConc` = **0**; `ImpOpEx` = **0** salvo que indiques otra cosa; `ImpTrib` = **0** en la Factura C que emitimos (sin percepciones), salvo régimen concreto que indiques.  
   - `MonId` = **PES**; `MonCotiz` = **1**.  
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
   Proponemos un tripwire / alerta al **70–80%** del tope de facturación de la categoría monotributo aplicable; vos elegís si miramos H vs K y el umbral exacto.  
   ¿Querés que dejemos ese flag ahora, o lo postergamos?

8. **Puntos de venta separados**  
   Confirmá que debemos registrar **dos** puntos de venta distintos: uno para **Comprobantes en línea** (manual) y otro para **WSFE/RECE**, y que al pasar de Manual → Wsfe **no** seguimos la numeración del ptoVta manual.

9. **Sign-off de producción**  
   ¿Podés firmar (mail o PDF) el OK de contador matriculado sobre este esquema **antes** del primer comprobante real en prod?

---

## B. Notas de crédito — timing RG 4540/2019

Normativa que estamos siguiendo (provisional): RG 4540/2019 arts. 2–3 — solo el emisor original; mismo receptor; asociar factura(s) con `CbtesAsoc`; emitir dentro de **15 días corridos** del hecho/situación que motiva la NC.

**Reglas de plata que pedimos confirmar** (diseño `design-974-subscription-arca-invoicing` §7; no son afirmaciones fiscales nuevas):

- La NC revierte **solo el fee SaaS** facturado (`ImpTotal` / `AmountArs` = fee de banda revertido; mismo mapeo Imp* que la Factura C: `ImpNeto` = `ImpTotal`, `ImpIVA` = 0).  
- **Nunca** suma la comisión de Mercado Pago Suscripciones al importe de la NC.  
- NC parciales OK mientras el acumulado ≤ saldo restante de la factura original; una reversión de ciclo completo = saldo completo restante.  
- En reembolsos por **arrepentimiento**, la **plataforma absorbe** la comisión MP; el clawback con MP es solo de ledger, **no** un importe ARCA.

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

- **Una Factura C por cada cobro autorizado** (`Authorized` / `AuthorizedPaymentId`); ninguna por intentos fallidos (diseño `design-974-subscription-arca-invoicing` §5 / §9.4).  
- Claves de reconciliación previstas (mismo diseño §9.4): `SubscriptionCharge.Id` ↔ `PlatformSubscriptionInvoice.SubscriptionChargeId`; `AuthorizedPaymentId`; `(PtoVta, CbteTipo, CbteNro)`; `CAE` + `CAEFchVto`; NC ↔ `OriginalInvoiceId` + `ExternalRefundId`.  
- Bandas comerciales B0–B4 (cuota mensual final, Factura C): B0 **19.999** ARS → B4 piso **349.999** ARS (`design-972-subscription-billing` / ADR-0011; no son afirmaciones fiscales).  
- Liquidación Mercado Pago Suscripciones: **`PARAM_MP_SETTLEMENT_DAYS` = 10** (decisión Gonzalo 2026-10-28; `design-972` / ADR-0011).  
- Comisión MP Suscripciones: **4,49% + IVA** (página Suscripciones de Mercado Pago, citada en `design-972` / ADR-0011); la plataforma la absorbe (no se suma al precio de banda ni a la NC).  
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
