# Monotributo tripwire (task-974)

> **Estado (ADR-0017, 2026-12-01):** con `Billing:SubscriptionsEnabled = false` no se emiten cuotas SaaS a comercios, por lo que el tripwire no recibe facturas de suscripción. El servicio sigue desplegado y aplicará cuando se active la facturación B2B a distribuidores/marcas bajo el mismo CUIT monotributista.

**Owner of thresholds:** ArggonStores Finance · **Tax interpretation:** Legal + contador · **Updated:** 2026-11-09 (ART)
Nothing here is tax advice. The tripwire only alerts; the contador decides recategorization and any regime exit.

## Context
- SaaS band fees are invoiced as **Factura C** (Concepto 2, services) under Gonzalo's personal monotributo CUIT `[RELAYED]`.
- Gonzalo is registering fresh at categoría **A** (relayed by Agent Lead, 2026-11-09).
- For services, the monotributo ceiling is categoría **K** (Legal-verified, relayed 2026-11-09).

## Parameters (config, never hard-coded)

| Key | Default | Source |
|---|---:|---|
| `monotributo_cap_ars` | 12.009.410,45 | Categoría A, ingresos brutos anuales. ARCA https://www.arca.gob.ar/monotributo/categorias.asp, values from 1/08/2026 (accessed 2026-11-03) |
| `monotributo_cap_label` | `A 2026-08` | — |
| `monotributo_exit_cap_ars` | 126.610.838,75 | Categoría K, same ARCA table; regime exclusion per Ley 24.977 Anexo art. 20 a) |
| `monotributo_exit_cap_label` | `K 2026-08` | — |

Ops/Finance update these by hand after a recategorización (contador-confirmed) or when ARCA republishes the tables (about Feb and Aug; Anexo art. 52). No auto-scrape.

## Metric
- `rolling_12m` = sum of `ImpTotal` on WSFE-authorized Factura C (with a CAE) − `ImpTotal` of linked Notas de Crédito C, over the 12 calendar months ending on the evaluation date. `CbteFch` is read as an America/Argentina/Buenos_Aires date.
- Exclude failed Mercado Pago attempts, drafts, and rejected or never-authorized numbers. Never use MP settlement or MRR as the compliance figure.
- While there are fewer than 12 months of invoices: also compute `annualized = rolling_sum × 12 / months_since_first_invoice` (minimum 1) and alert on whichever of rolling or annualized trips first. Label it as annualized.
- Projection FYI (on by default): paying MRR × 12 at each store's current band fee; counts Active stores and PastDue stores still in the 10-day grace; excludes trials, ReadOnly, Suspended and cancelled stores; checked against the same thresholds and labeled "projection".
- Run daily (weekly at minimum).

## Alert tracks

| Track | 70% (Watch) | 85% (Urgent) | 100% (Breach) | Meaning |
|---|---:|---:|---:|---|
| Recategorization (A) | 8.406.587,32 | 10.207.998,88 | > 12.009.410,45 | Talk to the contador about recategorizing at the next Feb/Aug window |
| Regime exit (K) | 88.627.587,13 | 107.619.212,94 | > 126.610.838,75 | Plan the exit from monotributo (RI / SAS) with the contador |

- Recipients: Finance, PM, and Gonzalo via Agent Lead.
- Alert on crossing only: notify when a track's level changes (None → Watch → Urgent → Breach, or back down), not on every run while it stays at the same level.
- Each trip writes an audit record (track, level, metric value, cap, label, evaluation date).
- No automatic category change, no tax filing, no blocking of charges or invoices.

## Unit-price limit
The $716.840,77 max unit price applies only to venta de cosas muebles (Ley 24.977 Anexo arts. 2 c) and 20 c)). SaaS fees are services, so there is **no block** `[NO VERIFICADO: Finance reading of statute + ARCA table; Legal + contador to confirm]`. At most a disabled hook marked N/A for services.

## Open items (contador / Legal)
- Does ARCA annualize a new registrant's first-year income for the first recategorización? `[NO VERIFICADO]`
- Does Gonzalo's earlier 1–2 month registration (cancelled) affect re-registration? `[NO VERIFICADO]`
- If invoicing moves to a company CUIT (e.g. an SAS), this tripwire must be re-scoped.
