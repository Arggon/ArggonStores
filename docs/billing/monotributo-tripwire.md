# Monotributo tripwire — Finance-owned thresholds

**Owner:** ArggonStores Finance  
**Audience:** PM (board task), Engineer (implementation), Legal & Contador (tax interpretation)  
**Created:** 2026-11-03 (America/Buenos_Aires)  
**Status:** Finance recommendation. Not a purchase, billing change, or tax filing. Contador decides category changes and any exit to Responsable Inscripto / SAS. Legal owns tax interpretation.

**CUIT context (relayed, not Gonzalo-direct):** SaaS subscription fees are planned to be invoiced as Factura C under Gonzalo’s personal monotributo CUIT. Marked `[RELAYED]` until Gonzalo confirms.

**Band fees (ARS / month, final under monotributo Factura C):** B0 19.999 · B1 44.999 · B2 99.999 · B3 199.999 · B4 349.999, indexed quarterly by INDEC IPC per product policy. Sources for band amounts: Finance `sales-bands-proposal.md` / pricing model (agent-relayed prices).

---

## 1. Official caps and unit-price rule (researched 2026-11-03)

### 1.1 Gross-income caps (ingresos brutos anuales)

**Source (official table):** ARCA — Montos y categorías vigentes  
https://www.arca.gob.ar/monotributo/categorias.asp  
Accessed: **2026-11-03**. Values of application **desde el 1/08/2026**.

| Categoría | Ingresos brutos anuales (tope) |
|---|---:|
| A | $12.009.410,45 |
| B | $17.595.182,74 |
| C | $24.670.494,31 |
| D | $30.628.651,43 |
| E | $36.028.231,33 |
| F | $45.151.659,41 |
| G | $53.995.798,87 |
| **H** | **$81.924.660,37** |
| I | $91.699.761,90 |
| J | $105.012.519,20 |
| **K** | **$126.610.838,75** |

Same figures on the AFIP/ARCA help page as the maximum for categoría K:  
https://www.afip.gob.ar/monotributo/ayuda/que-es.asp · Accessed **2026-11-03**.

The live table publishes **impuesto integrado** and **total** columns for both **Locaciones y prestaciones de servicios** and **Venta de cosas muebles** through categoría **K**. Regime exclusion for exceeding ingresos brutos is tied to the categoría **K** ceiling (Ley 24.977 Anexo art. 20 inc. a, as amended by Ley 27.743).

**H vs K for services (open item):** An earlier Finance note treated **H** as the practical services ceiling. The current official table and Ley 27.743 text support categories through **K** for servicios as well. **Which category Gonzalo is in, and whether any operational constraint still treats H as the planning ceiling, is for the contador.** Until settled, the tripwire uses a **configurable** cap parameter (see §3); Finance recommends defaulting the *operational* primary cap to the **registered** category’s tope, and also exposing a secondary watch against **K** (regime exit). `[NO VERIFICADO]` tax interpretation · Legal + contador.

### 1.2 Precio unitario máximo

| Item | Value / rule | Source |
|---|---|---|
| Current max unit price | **$716.840,77** | ARCA categorías table column **“Precio unitario máximo para venta de cosas muebles”**, valores desde 1/08/2026. https://www.arca.gob.ar/monotributo/categorias.asp · Accessed 2026-11-03 |
| Applies to | **Only venta de cosas muebles** (sale of movable goods / products) | Ley 24.977 Anexo art. 2º, tercer párrafo, **inc. c)** (texto actualizado vía Ley 27.743 art. 86): *“El precio máximo unitario de venta, **solo en los casos de venta de cosas muebles**, …”* · https://servicios.infoleg.gob.ar/infolegInternet/anexos/50000-54999/51609/texact.htm · Accessed 2026-11-03 |
| Exclusion causal | Same scope | Ley 24.977 Anexo art. 20 **inc. c)**: exclusion when *“El precio máximo unitario de venta, **en el caso de contribuyentes que efectúen ventas de cosas muebles**, …”* · same Infoleg URL · Accessed 2026-11-03 |
| Regulatory gloss | “precio de contado de cada unidad del **bien** ofrecido o comercializado” | Decreto 1/2010 (reglamentación del Anexo), art. 22 · https://servicios.infoleg.gob.ar/infolegInternet/anexos/160000-164999/162518/norma.htm · Accessed 2026-11-03 |

ARCA’s plain-language restriction also frames it as products: *“El precio máximo unitario de venta de tus **productos** supera los $ 716.840,77.”*  
https://www.afip.gob.ar/monotributo/ayuda/que-es.asp · Accessed 2026-11-03.

### 1.3 Update / indexing cadence

- **Statutory:** Ley 24.977 Anexo **art. 52** (Ley 27.743 art. 94): montos máximos de facturación, alquileres, impuesto integrado, cotizaciones and the unit-price amount in art. 2º c) **se actualizan semestralmente** from fiscal year 2025, in **enero y julio**, by the IPC variation for the prior calendar semester. AFIP/ARCA publishes the new amounts. Same Infoleg URL · Accessed 2026-11-03.
- **In practice (observed):** ARCA published the current table as **valores de aplicación desde el 1/08/2026** (post–first-half 2026 IPC). Recategorización windows remain **febrero y agosto** (últimos 12 meses). https://www.arca.gob.ar/monotributo/ayuda/recategorizacion.asp · Accessed 2026-11-03; https://www.argentina.gob.ar/noticias/comienza-la-primera-recategorizacion-del-2026-para-monotributistas · Accessed 2026-11-03.
- **Finance ops implication:** Cap and unit-price parameters must be **updatable** when ARCA republishes (expect ~Feb and ~Aug each year). Do not hard-code forever.

---

## 2. Does B4 cross the unit-price limit?

**Finance answer: No applicable unit-price limit for ArggonStores SaaS band fees.**

1. Subscription fees are **locaciones / prestaciones de servicios** (SaaS), invoiced as Factura C Concepto 2 — not *venta de cosas muebles*.
2. Ley 24.977 Anexo art. 2º c) and art. 20 c) limit the precio máximo unitario **solo** to sales of movable goods. Official ARCA column is labeled the same way.
3. Therefore **B4 at ARS 349.999 does not engage the $716.840,77 unit-price exclusion**, nor would a higher indexed band fee, **as long as the activity remains a service**. `[Finance reading of statute + ARCA table]` · Confirm with **Legal + contador** before treating as closed. Anything beyond that framing is `[NO VERIFICADO]`.

**Even if the limit wrongly applied to services (counterfactual):**  
349.999 / 716.840,77 ≈ **48,8%** of the current goods unit-price max — **below** the limit today.

**After plausible IPC indexing of the B4 fee `[SUPUESTO — example only, not a forecast]`:**  
If product policy raises B4 by the same ~16,85% semester move that ARCA applied to monotributo tables for 1/08/2026, illustrative B4 ≈ 349.999 × 1,1685 ≈ **408.774** — still under 716.840,77. Crossing 716.840 would require cumulative fee inflation of roughly **+105%** from today’s B4 without a matching ARCA unit-price update — and **still would not matter for services** under the statute as read above.

**Engineer note:** Do **not** block B4 issuance on a unit-price check for SaaS. Optionally keep a **disabled / N/A for services** config hook if Legal later wants a goods SKU path. Recheck only if product ever sells *cosas muebles* under the same CUIT.

---

## 3. Tripwire threshold specification (Finance-owned)

### 3.1 Purpose

Early warning that rolling Factura C revenue is approaching the monotributo category (or regime) ceiling, so the contador can plan recategorization or exit to **Responsable Inscripto** / **SAS** — **not** an automatic tax filing or category change.

### 3.2 Cap parameter

| Parameter | Spec |
|---|---|
| `monotributo_cap_ars` | **Configurable** decimal (ARS). **Required.** Updated whenever ARCA republishes category tables (expect Jan/Jul statutory; Feb/Aug application in practice). |
| Recommended default at build | Set to the **tope de ingresos brutos of Gonzalo’s current registered categoría** (contador-confirmed). Until registration category is confirmed, use **H = 81.924.660,37** as the *conservative operational* primary cap and also compute against **K = 126.610.838,75** as a secondary “regime exit” watch. `[ASSUMPTION]` pending contador. |
| `monotributo_cap_label` | Free text, e.g. `"H 2026-08"` / `"K 2026-08"`, for alert copy and audit. |
| Who updates | Ops / Finance after ARCA publish; contador confirms category. **Not** auto-scraped without human check. |

### 3.3 Window and metric

| Item | Spec |
|---|---|
| Window | **Rolling 12 calendar months**, ending on the evaluation date (aligned with Anexo art. 9 / art. 20 “últimos doce meses”). Daily or at least weekly job is fine; alert on crossing. |
| Metric | `rolling_12m_ingreso_bruto` = **sum of ImpTotal (or ImpNeto; same under Factura C ImpIVA=0) on issued Factura C** for ArggonStores subscription fees **minus** ImpTotal of related **Notas de Crédito C** in the same window. |
| Data source | **Issued electronic invoices only** (WSFE-authorized with CAE), keyed by PtoVta + CbteTipo + CbteNro / ChargeId as elsewhere in #974. **Do not** use Mercado Pago settlement, authorized_payment, or MRR alone as the compliance metric. |
| Include | All Factura C for band fees under the monotributo CUIT in scope. |
| Exclude | Failed MP attempts with no invoice; drafts; rejected WSFE numbers that were never authorized. |
| Credit notes | Full and partial NC C that reverse SaaS fees reduce the rolling total (cannot credit more than remaining invoice — already in #974 rules). |

### 3.4 Alert thresholds

| Level | Condition | Action (product / ops) |
|---|---|---|
| **Watch (70%)** | `rolling_12m_ingreso_bruto ≥ 0.70 × monotributo_cap_ars` | Notify Finance + PM + Gonzalo (via Agent Lead). Contador loop for recategorization outlook. No auto category change. |
| **Urgent (85%)** | `rolling_12m_ingreso_bruto ≥ 0.85 × monotributo_cap_ars` | Same recipients + escalate: schedule contador decision on category change **or** exit path (RI / SAS). Freeze self-serve moves that would *materially* accelerate revenue only if Gonzalo/Lead approve that ops rule later — **out of scope for v1 tripwire**. |
| **Breach (100%)** | `rolling_12m_ingreso_bruto > monotributo_cap_ars` | Immediate escalations; contador owns exclusion / RI steps. Platform must not invent tax filings. |

Rationale for 70% / 85% (vs prior Finance 70–80% note): matches the outside AI review the PM is turning into board tasks; 85% gives a second stage before the hard ceiling while keeping the first alert early enough for IPC + growth. Prior 70–80% band is **superseded for this tripwire** by 70 / 85.

### 3.5 Optional forward projection (recommended, non-blocking)

| Signal | Spec |
|---|---|
| `projected_12m` | `current_mrr_factura_c × 12` where MRR = sum of active paying stores’ **current** band fee (authorized preapprovals / current price), **not** including trials. |
| Alert | Soft FYI if `projected_12m ≥ 0.70 × cap` even when trailing rolling is lower — capacity planning only. Label clearly as **projection**, not ingresos brutos. |

### 3.6 Ownership boundaries

- **Finance:** owns numeric thresholds, cap parameter values after ARCA updates, and example math.
- **Legal:** owns whether H vs K applies for servicios, CUIT holder strategy, and any tax-law reading.
- **Contador:** decides recategorization, exclusion response, and RI / SAS timing. **Nothing in this tripwire is a tax opinion.**
- **Engineer:** implements metric + alerts from issued invoices; parameters not hard-coded constants without a config surface.

---

## 4. Example math (labeled examples only — not live figures)

**Caps used (valores desde 1/08/2026):** H = 81.924.660,37 · K = 126.610.838,75.

| Example | Cap | 70% | 85% |
|---|---|---:|---:|
| Primary watch @ H | H | **57.347.262,26** | **69.635.961,31** |
| Regime watch @ K | K | **88.627.587,13** | **107.619.212,94** |

**Example A — blended ARPU (from prior Finance mix, `[EJEMPLO]`):**  
ARPU 48.499 / mo → 581.988 / yr per paying store.  
Stores to ~70% of H ≈ 57.347.262 / 581.988 ≈ **99** stores.  
Stores to ~85% of H ≈ 69.635.961 / 581.988 ≈ **120** stores.  
Stores to ~70% of K ≈ **152**; to ~85% of K ≈ **185**.

**Example B — all B4 `[EJEMPLO]`:**  
349.999 × 12 = 4.199.988 / yr per store.  
70% of H ≈ 57.347.262 / 4.199.988 ≈ **14** B4 stores.  
85% of H ≈ **17** B4 stores.  
70% of K ≈ **21**; 85% of K ≈ **26**.

**Example C — unit price (services N/A):** B4 349.999 vs goods max 716.840,77 → **not applicable**; counterfactual ratio ≈ 48,8%.

---

## 5. Sources checklist (access date 2026-11-03 unless noted)

1. ARCA categorías: https://www.arca.gob.ar/monotributo/categorias.asp  
2. ARCA/AFIP “¿Qué es el monotributo?”: https://www.afip.gob.ar/monotributo/ayuda/que-es.asp  
3. ARCA recategorización: https://www.arca.gob.ar/monotributo/ayuda/recategorizacion.asp  
4. Ley 24.977 Anexo (texto actualizado Infoleg): https://servicios.infoleg.gob.ar/infolegInternet/anexos/50000-54999/51609/texact.htm — esp. art. 2º c), art. 20 a/c, art. 52  
5. Decreto 1/2010 reglamentación art. 22: https://servicios.infoleg.gob.ar/infolegInternet/anexos/160000-164999/162518/norma.htm  
6. Argentina.gob.ar recategorización 2026 note: https://www.argentina.gob.ar/noticias/comienza-la-primera-recategorizacion-del-2026-para-monotributistas  

Prior Finance cross-refs (do not edit repo from here): `sales-bands-proposal.md` §6 · `respuestas-finanzas-es.md` B1 · Legal `cuit-holder-comparison.md` (read-only).

---

## 6. Handoff to PM / Engineer

**PM board task (3) — Finance owns thresholds:** this file.  
**B4 vs unit price:** does **not** cross; limit is **goods-only** per statute + ARCA column. Contador/Legal to confirm.  
**Sign-off summary (10):** PM drafts `docs/billing/contador-signoff-summary-974.md`; Finance will review that PR when opened. Nothing goes to the contador without Gonzalo’s OK.

**Implementation sketch for Engineer (non-binding):**

```
rolling = sum(FC.ImpTotal in [t-12m, t]) - sum(NC.ImpTotal linked in window)
pct = rolling / monotributo_cap_ars
alert 70% / 85% / >100%
optional: mrr_paying * 12 vs same thresholds (projection flag)
unit_price_check: skipped when activity = services / Factura C SaaS
```
