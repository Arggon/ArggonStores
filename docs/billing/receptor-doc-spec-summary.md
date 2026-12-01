# Receptor document fields — SPEC summary (task-974-receptor-doc-required)

> **Status update (ADR-0017, 2026-12-01):** the store-subscription billing this spec describes is **switched off** (`Billing:SubscriptionsEnabled = false`); the official cloud is free for merchants. The receptor profile, the API-served IVA condition options and the fail-closed `RECEIVER_CUIT_MISSING` rule are retained for future B2B distributor/brand invoicing.

**Source:** Product Designer SPEC **rev 4** (2026-11-09), box path `/workspace/arggonstores-ux/task974-receptor-doc/SPEC.md` (plus `SOURCES.md`, `evidence/`). This file is a concise board/repo summary only — the box SPEC is the full source of truth.

**Status:** DRAFT design summary. Pending contador sign-off on fiscal mappings marked below. **Deadline: 2026-12-01** — from that date ARCA WSFEv1 rejects CAE requests without `CondicionIVAReceptorId` (error 10246; WSFEv1 manual v4.8 changelog).

**Issuer (platform):** Factura C under Gonzalo's personal CUIT as a monotributista (confirmed 2026-11-09 via Agent Lead). The CUIT number is not recorded here.

**Receptor:** the **store owner / store** billed for the subscription (not a shopper).

---

## Decisions (rev 4)

| Id | Decision |
|---|---|
| D1 | Canonical UI: **"Datos para tu factura"** on Mi suscripción (`/inventory/subscription`), gated by `CanUseBilling` (not catalog mutate). |
| D2 | **DECIDED:** trial → paid is a **2-step** flow: (1) receptor data, then (2) payment. Payment CTA stays locked until step 1 is saved. |
| D3 | User picks Condición frente al IVA from an **API-served options list**. Document type is **derived** (never typed): Monotributo / RI / Exento → CUIT (80); Consumidor final → DNI (96). Web never hard-codes condition IDs or labels. |
| D4 | Separate receptor billing profile, prefilled once from ticket fiscal data; user must confirm with Guardar. |
| D5 | Default when nothing to prefill: Consumidor final + DNI (96) — product rule, still **[PENDIENTE CONTADOR]** for B2B store owners. Prefill of a known real condition wins. |
| D6 | Fail-closed `RECEIVER_CUIT_MISSING` is visible (Mi suscripción callout + ManagerLayout banner when access banner is not showing). |

**Rev 3 Engineer answers:** Q8 — after a valid save, worker plan re-queues that store's `RECEIVER_CUIT_MISSING` invoices once (idempotent; `CbteFch` window; out-of-window → manual review; no issuance promise in copy). Q9 — manual CAE is **not** this PR; future PlatformAdmin-only "Verificar en ARCA" (no free-typed CAE); blocked on WSFE adapter + Security.

---

## Surfaces

- Canonical form on Mi suscripción; trial→paid stepper when incomplete.
- ManagerLayout fail-closed banner → `/inventory/subscription#receptor-billing`.
- Store-details keeps ticket fiscal data only + helper link to the receptor form.
- PlatformAdmin "Verificar en ARCA" is **out of scope** for this UI (see `task-974-manual-record-cae-admin`).

## Fields (order)

1. Condición frente al IVA — radios from options API (server allowlist). **"IVA No Responsable"** and **"Sujeto No Categorizado"** never offered.
2. Tipo de documento — read-only derived chip (CUIT / DNI).
3. CUIT or DNI number — validated; display formatted; store normalized digits.
4. Nombre o razón social — required.

## Options source

1. With ARCA adapter: `FEParamGetCondicionIvaReceptor(ClaseCmp="C")`, cached, intersected with allowlist.
2. Until then: contador-signed `ConditionSeed` ∩ allowlist. **Until Q1 is signed, seed stays empty → UI "no options" / fail-closed (blocks save).**

DocTipo 80 = CUIT and 96 = DNI are **verified** (WSFEv1 v4.8). Exento → 80 remains **[ASSUMPTION]**.

---

## Blockers / open (contador)

| # | Item | Blocks |
|---|---|---|
| **Q1** | Sign the `CondicionIVAReceptorId` table for class C from a live homologation param call; re-check before prod | **Saving any receptor profile**; automated prod before 2026-12-01 |
| Q2–Q7 | CF default for B2B; Exento→80; CUIL/CDI; DNI length; No Responsable off via live list; Comprobantes en línea parity | Mostly config / none for UI start |

Legal research answers applied in rev 2/3 are provisional (non-lawyer / non-contador) until the contador signs.

---

## Engineering dependencies (from SPEC)

- Worker `LoadContextAsync` must read the new receptor profile and derive DocTipo (stop hard-coding 80).
- Options endpoint + mapping class (`ReceptorDocRules`) for key → DocTipo / label only; IDs from runtime/seed.
- After save: re-queue plan for `RECEIVER_CUIT_MISSING` (Q8). `receptorRequeueEnabled` is an **API copy switch** (SPEC §8 / AC-24): the profile GET exposes it so Web can choose R-15/R-16 vs the -alt copy once the re-queue has shipped — it is **not** a feature gate that blocks the re-queue itself.
- `PlatformCaeRequest` must carry resolved `CondicionIVAReceptorId` before automated prod.

Designer UI sign-off at the eng head still required. Full copy, ACs (AC-1…AC-24), and a11y rules live only in the box SPEC.
