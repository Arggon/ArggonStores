# Legal (en) — drafts

English translations of the Spanish legal drafts. **Spanish is authoritative** on conflict.

| Document | File | Issue |
|---|---|---|
| Merchant Agreement | [merchant-agreement.md](merchant-agreement.md) | #744 |
| Annex A — Data processing terms (Ley 25.326 art. 25) | [data-processing-annex.md](data-processing-annex.md) | #744 |

> Drafts pending lawyer review. Not in force in production.
> Primary: `docs/es-AR/legal/`.

## Acceptance retention (#1004 / #1009)

`MerchantAgreementAcceptances` rows and published `MerchantAgreementDocuments` snapshots are **out** of the 90-day operational purge (#1003) and store-delete cascades. Keep them until **5 years after the commercial relationship ends** (provisional — CCyC art. 2560; **lawyer to confirm**), then destroy under an audited process. IP and User-Agent are stored only as acceptance evidence (Ley 25.326 art. 6) — privacy policy must say so (Legal TODO).
