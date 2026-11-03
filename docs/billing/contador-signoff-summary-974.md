# DRAFT — Resumen de sign-off para el contador (#974)

**Estado:** DRAFT — **no enviar**. Esperar OK de Gonzalo.  
**Para:** Contador matriculado (Argentina)  
**De:** Gonzalo (ArggonStores)  
**Fecha borrador:** 3 de noviembre de 2026  
**Asunto:** Resumen corto del esquema Factura C / NC de suscripciones (sign-off)

**Origen del pedido de tareas relacionadas:** source: external AI review, pending contador sign-off.  
Este borrador **no** modifica las afirmaciones fiscales del brief largo (`docs/billing/contador-brief-974.md`).

---

## 1. Mapeo Imp* previsto (Factura C) — `[ASSUMPTION]` a confirmar

- Emisor: CUIT monotributo (persona humana); comprobante **Factura C** (`CbteTipo` 11; NC 13 — a confirmar).
- `Concepto = 2` (servicios) con `FchServDesde` / `FchServHasta` = período del ciclo.
- `ImpTotal` = `ImpNeto` = fee de la banda / `AmountArs` del ciclo (cuota SaaS).
- `ImpIVA` = **0**; **sin** `AlicIva`.
- `ImpTotConc` = 0; `ImpOpEx` = 0 salvo indicación; `ImpTrib` = 0 en la C que emitimos.
- `MonId` = **PES**; `MonCotiz` = 1.
- Una Factura C por cobro autorizado; ninguna por intentos fallidos.

## 2. Regla de `CbteFch`

- `CbteFch` (y fecha del QR) = **fecha de aprobación del cobro / ciclo pago verificado**.
- **No** usar la fecha de liquidación de Mercado Pago (`PARAM_MP_SETTLEMENT_DAYS` = 10 es solo cash-arrival).
- Ventana ARCA permitida: a menudo se cita ≈ ±10 días — **`[NO VERIFICADO]`** para este CUIT/WSFE; el contador confirma.

## 3. Política si emitimos tarde (fuera de ventana)

- Alertar a ops.
- **No** atrasar / backdatear `CbteFch`.
- **No** sustituir por fecha de liquidación.
- Bloquear emisión automática y seguir el runbook (modo manual / decisión ops) hasta estar otra vez en ventana o tener instrucción del contador.

## 4. Runbook de notas de crédito (NC)

Normativa provisional citada: RG 4540/2019 (15 días corridos; `CbtesAsoc`; mismo receptor). Pedimos confirmación escrita en el brief largo.

Reglas de plata a confirmar (diseño interno; no son derecho tributario inventado):

- La NC revierte **solo el fee SaaS** (mismo mapeo Imp*); **nunca** suma la comisión MP Suscripciones.
- Parciales OK mientras el acumulado ≤ saldo de la factura; ciclo completo = saldo restante.
- En **arrepentimiento**, la plataforma absorbe la comisión MP (ledger); no es importe ARCA.
- Chargeback ganado por el comercio: **sin NC**. Cancelación antes de emitir: **sin factura y sin NC**.

Timeout / respuesta ilegible de WSFE: no soltar `CbteNro`; reconciliar con `FECompConsultar` antes de reintentar (sin reintento a ciegas).

---


## 4b. Pregunta abierta — precio unitario máximo (NO VERIFICADO)

Finance lee que el tope **$716.840,77** (ARCA, desde 1/08/2026) aplica solo a **venta de cosas muebles**, no a servicios SaaS. B4 (349.999) quedaría ~49% de ese tope solo en un contrafactual. **Confirmá con Legal** si el límite aplica o no a locaciones/prestaciones de servicios bajo nuestro CUIT. No tratamos eso como hecho de producto hasta tu OK.

## 5. Pedido

Confirmá por escrito (mail o PDF) OK / correcciones sobre §§1–4. El brief completo con preguntas A/B sigue en `docs/billing/contador-brief-974.md`.

**DRAFT — hold Gonzalo — nothing sent.**
