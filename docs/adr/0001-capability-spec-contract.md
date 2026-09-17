# ADR-0001: Capability spec contract under ArggonManager

- **Status:** Proposed (Accepted on merge)
- **Date:** 2026-09-16
- **Deciders:** ArggonStores-am maintainers
- **Scope:** every file in `docs/specs/spec-<capability>-NNN.md`

## Context

The spec corpus (138 files, migrated 1:1 from OpenSpec in 2026-09-16) passes
`arggon spec validate`, but `arggon spec analyze` surfaced structural debt
inherited from OpenSpec's change-delta model, which restated requirements in
every change that touched them:

- 1 requirement-level duplicate already diverging (silent-401-refresh
  specified in both `api-client-error-handling-001` and
  `session-persistence-100` with contradictory fallbacks).
- 6 consolidation opportunities (see
  `task-consolidate-duplicated-specs-per-audit`), including one behavior
  ("Card list uses vertical stacking") maintained verbatim in 4 files.
- 6 specs with `TBD` purposes, 12 vague-quantifier findings, 68 specs that
  document no error paths, and a `## Design` section holding migration
  provenance instead of a behavioral synopsis.

Duplicated or vague normative statements are not a style problem: specs are
the source of truth for behavior in this repo. Two copies of one requirement
mean two sources of truth that drift (one already has).

## Decision

1. **Template.** Every capability spec has:
   - Frontmatter: `spec_id`, `title`, `status: proposed|implemented|superseded`,
     `created`. `implemented` means the behavior ships and the scenarios are
     verified against the actual implementation.
   - `## Purpose` — why the capability exists: problem, scope, invariants. No
     placeholders. Last line (italic) may record consolidation/migration
     provenance.
   - `## Synopsis` — the capability's behavior in one glance: 3–6 normative
     sentences a reviewer can verify against the code. Not history, not
     implementation detail.
   - `## Acceptance criteria` — `### Requirement:` blocks with
     `#### Scenario:` Given/When/Then statements (SHALL-normative), followed
     by a `### Verification checklist` mapping each requirement to one
     checkable item.
2. **One requirement, one owner.** A normative statement lives in exactly one
   spec. Other specs cross-reference it by `spec_id` instead of restating it.
   Cross-capability patterns (pagination, mobile card list, pager) get their
   own shared spec. When two specs must state the same contract boundary,
   one is authoritative and the other links.
3. **Error paths are part of the contract.** Every capability spec documents
   its failure scenarios (WHEN/THEN) — verified against the actual
   implementation, never invented. If the code lacks handling the spec must
   have, the gap is filed as a bug/task; the spec records the real behavior
   in the meantime and says so.
4. **Consolidation precedes rewrite.** The audit's 6 consolidations are
   applied before the per-spec contract rewrite, so content is reconciled
   once, in files that will survive.
5. **Gates.** `arggon spec validate` must be clean (0 errors / 0 warnings).
   `arggon spec analyze` must end with zero non-orphan findings.
   `spec-orphaned` warns are accepted for the shipped-behavior reference
   corpus until real work items cite their specs — they are never gamed with
   synthetic citations.
6. **Language.** Specs are written in English, in product behavior terms
   (already the standard in `docs/engineering.md`).

## Consequences

- The refactor runs as family waves (auth/session, api platform, cart,
  storefront, POS, UI/Blazor, tests/ops), each wave a PR with
  `spec validate` green; `spec analyze` re-run at each wave boundary.
- Behavior changes demanded by a spec but absent from the code are filed as
  tracker items, never silently absorbed into prose.
- `spec-orphaned` warns remain until items cite specs naturally; the count
  is reported at every wave boundary.
- Future spec changes review against this ADR; supersessions update this
  document's status rather than rewriting history.

## Alternatives considered

- **Keep OpenSpec-style deltas** (requirements restated per change): rejected
  — it is the mechanism that produced the drift.
- **Move everything to one spec per architectural layer**: rejected — the
  capability granularity matches how work items and code reviews are scoped;
  merging that far would create mega-specs nobody reads.
- **Auto-generate specs from code**: rejected for this corpus — specs carry
  product intent (the WHY) that code extraction cannot recover; generation is
  viable for future capabilities via `arggon spec new` + review.
