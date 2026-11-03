# DRAFT — Resumen de sign-off Factura C / NC (#974)

**Estado: DRAFT — no enviar.** Esperá OK de Gonzalo antes de mandar nada.  
**CUIT / esquema:** monotributo → Factura C por cuotas SaaS que cobra la plataforma a los dueños de tienda.  
**Fecha borrador:** 3 de noviembre de 2026 (America/Buenos_Aires).

Pedimos tu OK (o corrección) por sección. Firmá o marcá OK debajo de cada bloque. No inventamos derecho tributario: lo marcado `[ASSUMPTION]` / provisional es diseño nuestro a confirmar.

---

## 1. Mapeo Imp* (Factura C) — `[ASSUMPTION]`

- `Concepto = 2` (servicios) con `FchServDesde` / `FchServHasta` = período del ciclo.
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

## 4. Estado UNKNOWN (timeout / respuesta ilegible de WSFE)

Si después de persistir el `CbteNro` llega timeout o respuesta que no se puede parsear:

- **No** soltamos el número (`CbteNro` se queda).
- Pasamos a estado **Unknown** (o equivalente) hasta reconciliar.
- Antes de cualquier reintento: `FECompUltimoAutorizado` + `FECompConsultar(PtoVta, CbteTipo, CbteNro)`. **Sin reintento a ciegas** con otro número.
- Si ARCA autorizó → adoptamos CAE. Si rechazó / nunca llegó → según diseño: Rejected (y si nunca llegó, podemos conservar el número para auditoría y reemitir ese cobro con el **próximo** número).

**OK contador (§4):** ______________________  Fecha: __________

---

## 5. Runbook de notas de crédito (NC)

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

**OK contador (§5, incluido fuera de plazo):** ______________________  Fecha: __________

---

## Cierre

Brief completo con preguntas A/B: `docs/billing/contador-brief-974.md`.  
**DRAFT — hold Gonzalo — nothing sent.**
