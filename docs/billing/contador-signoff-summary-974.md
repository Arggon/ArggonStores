# DRAFT — Resumen de sign-off Factura C / NC (#974)

> **Estado (ADR-0017, 2026-12-01):** el esquema de cuotas SaaS a comercios está **desactivado** (`Billing:SubscriptionsEnabled = false`). Este resumen se conserva como referencia para la facturación B2B a distribuidores/marcas.

**Estado: DRAFT — no enviar.** Esperá OK de Gonzalo antes de mandar nada.  
**CUIT / esquema:** monotributo → Factura C por cuotas SaaS que cobra la plataforma a los dueños de tienda.  
**Fecha borrador:** 3 de noviembre de 2026 (America/Buenos_Aires).

Pedimos tu OK (o corrección) por sección. Firmá o marcá OK debajo de cada bloque. No inventamos derecho tributario: lo marcado `[ASSUMPTION]` / provisional es diseño nuestro a confirmar.

---

## 1. Mapeo Imp* (Factura C) — `[ASSUMPTION]`

- `Concepto = 2` (servicios) con `FchServDesde` / `FchServHasta` = período del ciclo.
- `FchVtoPago`: **pregunta abierta** (brief **A3**) — no inventamos la regla; confirmá si aplica y con qué valor/criterio.
- `ImpTotal` = `ImpNeto` = fee de la banda / `AmountArs` del ciclo.
- `ImpIVA` = **0**; **sin** array `AlicIva`.
- `ImpTotConc` = 0; `ImpOpEx` = 0 salvo que indiques otra cosa; `ImpTrib` = 0 en la C que emitimos.
- `MonId` = **PES**; `MonCotiz` = 1.
- Una Factura C por cobro autorizado; ninguna por intentos fallidos.

**OK contador (§1):** ______________________  Fecha: __________

---

## 2. Regla de `CbteFch`

- `CbteFch` (y fecha del QR) = **fecha de aprobación del cobro / ciclo pago verificado**.
- **No** usamos la fecha de liquidación de Mercado Pago (la liquidación a 10 días es solo llegada de plata).
- Ventana ARCA permitida: a menudo se cita ≈ ±10 días — **`[NO VERIFICADO]`** para este CUIT/WSFE. Confirmá la ventana real.

**OK contador (§2):** ______________________  Fecha: __________

---

## 3. Emisión tarde (SLA T+24h y fuera de ventana)

Propuesta operativa nuestra:

- Objetivo: emitir dentro de **T+24h** de la aprobación del cobro.
- Si falla o se atrasa: alertar a ops (DLQ / alerta); **nunca** backdatear `CbteFch`.
- Si ya estamos **fuera** de la ventana de `CbteFch` que vos confirmes: **bloquear** la emisión automática y mandar el caso a un **runbook** (ops / modo manual). No sustituimos por fecha de liquidación.

**OK contador (§3):** ______________________  Fecha: __________

---

## 4. UNKNOWN vs Rejected (numeración sin huecos — brief A5)

**Rejected (resultado R claro de ARCA)** — distinto de Unknown:

- Liberamos el `CbteNro` (null). Ese número **no** se consume.
- El próximo a asignar = **`FECompUltimoAutorizado + 1`** (numeración sin huecos / gap-free).

**Unknown** (timeout o respuesta ilegible **después** de persistir `CbteNro`) — distinto de Rejected:

- El número **se queda** mientras el caso está sin resolver.
- Antes de cualquier reintento: `FECompUltimoAutorizado` + `FECompConsultar(PtoVta, CbteTipo, CbteNro)`. **Sin reintento a ciegas** con otro número.
- Si ARCA **autorizó** → adoptamos el CAE.
- **Decisión Gonzalo 2026-11-03 (slice 1a / #1170), vía Agent Lead — no quemar el número:**
  - Si `FECompConsultar` confirma que ARCA **nunca recibió** el comprobante → **liberamos N** y **re-emitimos el mismo cobro como N** (gap-free A5); la auditoría queda en el **registro de intento** (Data ya tiene esa forma). El registro de intento es **independiente** de `CbteNro` (no está indexado por número): un N re-emitido tiene **dos** filas de intento y **una** factura.
  - Si la consulta **no puede confirmar** → seguimos en **Unknown** y **bloqueamos ese PtoVta** hasta resolver.
- Nota interna: el tripwire de monotributo se calcula por `CbteFch` en fechas ART y cuenta solo facturas con CAE autorizado.
- Pedimos tu OK (o corrección) sobre esta regla operativa; el pack sigue **DRAFT / sin enviar**.

**OK contador (§4):** ______________________  Fecha: __________

---

## 5. Puntos de venta Manual vs WSFE (brief A8)

Propuesta / pregunta (no inventamos el detalle operativo):

- Dos **puntos de venta** separados: uno para emisión **manual** (Comprobantes en línea) y otro para **WSFE/RECE** automático.
- El corrido Manual → WSFE **no** continúa la numeración del punto de venta manual (cada PtoVta tiene su propia secuencia).

**OK contador (§5 / A8):** ______________________  Fecha: __________

---

## 6. Runbook de notas de crédito (NC)

Normativa que estamos siguiendo (provisional): RG 4540/2019 — emisor original; mismo receptor; `CbtesAsoc`; **15 días corridos** del hecho que motiva la NC (cómputo exacto: ver brief B1).

Reglas de plata a confirmar (diseño interno; no son afirmaciones fiscales nuevas):

- La NC revierte **solo el fee SaaS** (mismo mapeo Imp*); **nunca** suma la comisión MP Suscripciones.
- Parciales OK mientras el acumulado ≤ saldo de la factura; ciclo completo = saldo restante.
- Arrepentimiento: la plataforma absorbe la comisión MP en ledger; no es importe ARCA.
- Chargeback ganado por el comercio: sin NC. Cancelación antes de emitir: sin factura y sin NC.

### Fuera de los 15 días (brief B4) — propuesta nuestra, pendiente de tu respuesta

No improvisamos un comprobante inventado. **Propuesta operativa pendiente de tu OK (pregunta B4 del brief):**

1. **No** emitir NC automática por el camino feliz si ya pasamos los 15 días corridos.
2. Alertar a ops / Finance / Legal; abrir el caso en el runbook.
3. Seguir **solo** la vía que vos indiques por escrito (por ejemplo: NC igual con observación, otro comprobante, o solo ajuste interno). Hasta tener esa respuesta, el sistema **bloquea** el auto-NC fuera de plazo.

No afirmamos cuál de esas opciones es la correcta ante ARCA: eso lo definís vos.

**OK contador (§6, incluido fuera de plazo):** ______________________  Fecha: __________

---

## 7. Pregunta abierta — abogado (retención constancia / #745 B2)

**Audience:** abogado matriculado (counsel). Contador: FYI only (distinct from the fiscal archive retention period — **pregunta abierta para el contador, brief A1 [NO VERIFICADO]**; 10y is our assumption, not settled).

**Pregunta:** ¿Las **constancias** de baja / arrepentimiento (Ley 24.240 art. 10 ter) y los pedidos de cancelación asociados deben retenerse **5 años** (hipótesis de trabajo alineada al **CCyC art. 2560**) o **3 años** (**Ley 24.240 art. 50**)? ¿Desde qué hito se computa el plazo (decisión / fin de relación comercial / otro)?

**Contexto provisional de producto** (no es norma): `RetainUntil` tentativo a 5 años; `LegalHold` de tienda bloquea el purge; el purge operativo de tienda **conserva** cancel requests + constancias; las **Notes** POS siguen el purge a **90 días**; las constancias entran en el **export** del comercio. Board: `task-745-b2-constancia-retention-purge` (bloqueado a merge de #1175).

**OK abogado (§7):** ______________________  Fecha: __________  Plazo elegido: 5y / 3y / otro: __________  Hito de cómputo: __________

## Cierre

Brief completo con preguntas A/B (y contexto comercial en **§C**: claves de reconcilación, bandas B0–B4, liquidación ~10 días, fee MP 4,49%+IVA): `docs/billing/contador-brief-974.md`.  
**DRAFT — esperá OK de Gonzalo; no mandamos nada.**
