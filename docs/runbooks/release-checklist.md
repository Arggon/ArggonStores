# Release checklist (manual validations)

Manual checks that cannot run in CI/automated suites. Run before tagging/announcing a release; file any failure as a bug with a recording.

## When to run it

Before each production release, or after changes to the areas listed below.

## Screen reader smoke — storefront cart toast (NVDA)

Origin: issue #411 / task-issue-15 (decision 2026-09-17: the mechanism is verified by automated coverage — axe snapshots + announcement tests; the real SR/browser pair is validated here).

**Prerequisites:** Windows with NVDA, Chrome and Firefox.

**Steps** — on `/marketplace/stores/principal`:

1. Add a unit product and a weight product (quantity modal).
2. Confirm "Producto agregado al carrito" is announced **exactly once** (polite) — pre-fix it announced twice (assertive + polite).
3. Confirm the cart status announcement ("Carrito: N artículos.") is heard without duplicating the toast text.
4. Confirm no residual announcement remains after auto-dismiss.

**Verification:** record results per pair (NVDA+Chrome, NVDA+Firefox) on the release note; any reproducible duplication is reopened as a bug with the recording.

## Rollback

N/A (verification only — no state changes).
