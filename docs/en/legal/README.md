# Legal (EN) — drafts

English translations. **Spanish in `docs/es-AR/legal/` is authoritative on conflict.**

| Document | File | Issue |
|---|---|---|
| Merchant Agreement | [merchant-agreement.md](merchant-agreement.md) | #744 |
| Annex A — Data processing terms (Ley 25.326 art. 25) | [data-processing-annex.md](data-processing-annex.md) | #744 |
| Personal-data inventory (tables / databases) | [personal-data-inventory.md](personal-data-inventory.md) | #741 |
| Consent and rights notice (arts. 14–16) | [consent-and-rights-notice.md](consent-and-rights-notice.md) | #741 |
| Transfer instrument assessment (MCA + DPA Argentina SCCs) | [2026-11-12-mca-dpa-argentina-transfer-instrument.md](../../legal/transfers/2026-11-12-mca-dpa-argentina-transfer-instrument.md) | Historical (ADR-0013, retired; ADR-0019 applies today) |
| Legal research (interim, not legal advice) | [2026-11-12-base-legal-transferencia-chile-central.md](../../legal/research/2026-11-12-base-legal-transferencia-chile-central.md) | Historical (ADR-0013, retired; ADR-0019 applies today) |

> Drafts subject to lawyer review. Not in force in production.
> Primary: `docs/es-AR/legal/`.
> Public page: `/privacy` (AAIP legend + transfer to the hosting in Brazil).

## Acceptance retention (#1004 / #1009)

`MerchantAgreementAcceptances` rows and published `MerchantAgreementDocuments` snapshots are **out** of the 90-day operational purge (#1003) and store-delete cascades. Keep them until **5 years after the commercial relationship ends** (provisional — CCyC art. 2560; **lawyer to confirm**), then destroy under an audited process. IP and User-Agent are stored only as acceptance evidence (Ley 25.326 art. 6) — `/privacy` states this under retention (provisional period; lawyer to confirm).
