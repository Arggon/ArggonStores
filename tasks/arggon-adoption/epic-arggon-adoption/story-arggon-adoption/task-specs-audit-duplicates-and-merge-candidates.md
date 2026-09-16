---
type: task
status: in_progress
id: task-specs-audit-duplicates-and-merge-candidates
title: "Specs audit: duplicates and merge candidates"
assignee: Arggon
parent: story-arggon-adoption
labels: [priority-high]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T17:26:08.643Z"
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-specs-audit-duplicates-and-merge-candidates.md
  Leaves live only under a story. id is the filename stem: task-specs-audit-duplicates-and-merge-candidates.
  CLI `arggon create task specs-audit-duplicates-and-merge-candidates` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Specs audit: duplicates and merge candidates

## Context

`docs/specs/` holds 138 capability specs migrated 1:1 from OpenSpec (2026-09-16). Owner asked for an exhaustive validation that there are no duplicates and no files that could be merged. This task is the audit itself (read-only); actionable consolidations are filed as follow-up tasks.

## Acceptance

- [x] Programmatic similarity pass over all 9,453 pairs (5-word-shingle text Jaccard, scenario-title Jaccard, requirement-title Jaccard, exhaustive verbatim shared-title extraction).
- [x] Manual review of every candidate pair against layer/surface/tenant boundaries (both specs fully read).
- [x] Every candidate classified with evidence: 1 true duplicate, 6 consolidations (incl. 1 split), 12+ verified keep-separate.
- [x] Recommendations with concrete merge targets and healthy-corpus estimate (~130–131 files from 138).
- [x] Actionable consolidation filed as follow-up task with a checklist (task-consolidate-duplicated-specs-per-audit).

## Notes

### 2026-09-16 @Arggon
**Scope (designated NEXT work item, priority-high per backlog decision 2026-09-16):** docs/specs/ holds 138 migrated capability specs; this task delivers an exhaustive duplicate/merge validation: (1) programmatic similarity pass over all 138 (shingle/Jaccard + title/slug similarity + exact shared requirement lines), (2) manual review of every candidate pair against capability boundaries (api-* vs blazor-* layers, per-surface scoping, store-isolation semantics), (3) classification: exact-duplicate / merge-candidate / legitimately-separate, with evidence, (4) recommendations with proposed merge targets. Output lands as a report comment on this item; actionable consolidations are filed as follow-up tasks. No spec files are modified by the audit itself.

### 2026-09-16 @Arggon
**AUDIT REPORT — docs/specs duplicates & merge validation (2026-09-16).**

Methodology: (1) programmatic pass over all 9,453 pairs — frontmatter + `## Design` stripped, 5-word-shingle text Jaccard + scenario-title Jaccard + requirement-title Jaccard + exhaustive verbatim shared-title extraction; (2) full manual read of both specs for every candidate, comparing WHEN/THEN content, layer (api-*/infrastructure vs blazor/pos/storefront/ui), surface (POS vs storefront vs admin vs platform) and tenant semantics. Corpus-wide similarity is LOW (max text-Jaccard 0.174): **no whole-file duplicates** — the real issues are requirement-level duplication and scope bleed.

**Finding 1 — DUPLICATE (highest confidence): `api-client-error-handling-001` ↔ `session-persistence-100`.** 001's "401 triggers silent refresh + retry" (5 scenarios: refresh attempt, failed refresh → logout, concurrent 401s queued, raw methods, public methods not intercepted) is fully restated in 100's "Silent 401 handling" — and already diverging: 001 says fallback is `AuthState.Logout()`; 100 routes through "the centralized token manager" and forbids direct token mutation. **Merge: 100 absorbs 001's 401-refresh requirement; 001 keeps only the ApiException contract** ("ApiClient throws ApiException", "no more InvalidOperationException").

**Finding 2 — MERGE: `cart-upsert-optimistic-concurrency-024` absorbs `cart-upsert-atomicity-023`.** 024's requirement "Atomicity of item replacement is preserved" restates 023's entire premise ("delete and re-add commit atomically or not at all"; "Failed update keeps previous items"). Same server-side upsert transaction, same failure mode. 023's "Cart create path is unchanged" and item-count requirements fold into 024. Result: one server-side cart-upsert persistence spec (atomicity + RowVersion concurrency).

**Finding 3 — MERGE: `rate-limiting-087` absorbs `storefront-order-rate-limiting-122`.** 087 is the central endpoint-policy spec and already asserts the order-creation policy exists, but that policy is only defined in 122. Identical conventions (per-IP partition, Retry-After, `RateLimiting:*` config); the POS vs storefront payment-preference routes are distinct endpoints — both requirement sets coexist in one file.

**Finding 4 — MERGE: `shared-dto-package-101` absorbs `api-dto-consolidation-002` + `blazor-dto-migration-014`.** Three thin change-deltas of one migration (library / API consumer / Blazor consumer). Verbatim shared scenario "Project reference exists"; overlapping Guid-consistency requirements. One shared-DTO spec with three requirement groups.

**Finding 5 — MERGE (split): `ui-component-upgrades-133` dissolves into `ui-design-foundation-134` + `ui-page-redesign-137`.** Motion duplicated (133 "Button active has press effect" vs 134 "Button press has spring feedback"); 137's Purpose claims Receipt/PendingOrdersSidebar/DonutChart improvements that live only in 133. Motion → 134; component token fixes → 137. The other ui-* files (brand 132, layouts 135, pages 137) are legitimately disjoint.

**Finding 6 — MERGE (partial, styling only): mobile card-list family — 027, 045, 046, 093.** "Card list uses vertical stacking" maintained verbatim in **4 files**; "Card has rounded border container" in 3; pager scenarios duplicated in 027/093 although `shared-pager-navigation-102` owns pager behavior. **Extract a shared `mobile-card-list-pattern` spec** (mirroring 102) owning spacing/container/stacking; fold 045+046 into one dashboard-mobile spec; page-specific card content stays per page.

**Verified KEEP-SEPARATE (manual review, with layer/surface rationale):** money-formatting-064 vs api-money-formatting-005 (UI rendering vs API receipt renderer); stock-quantity-formatting-107 vs 064 (quantity vs currency); rate-limit-ui-feedback-086 (frontend) vs backend policies; cart 020/021/022 (client mutation queueing / observability / state model — distinct concerns); result-error-handling-092 vs controller-error-handling-038 vs api-client-error-handling-001 (three layers); checkout-facade-030 vs customer-checkout-042 vs pos-checkout-payment-073 (facade/storefront/POS UI); pagination 096/119/102 (API push-down / client URL state / shared component — 119 should cross-reference 102 instead of restating "Single page hides controls"); customer-session-044 / refresh-tokens-089 / token-manager-130 / session-persistence-100 (clean server→client chain); application-service-unit-tests-007 vs service-unit-tests-099 (Application vs Blazor services — rename 099 to `blazor-service-unit-tests` suggested); inventory-alerts-table-055 vs dashboard-stock-alerts-mobile-046 (desktop vs mobile); customer-accounts-041 vs customer-profile-pages-043 (same scenario title, divergent WHEN/THEN — rename suggested); ui-brand-identity-132/134/135/137 (disjoint). Only corpus-wide verbatim requirement-title collision: "Environment variable override" in connection-pool-config-037 + cors-config-039 — boilerplate pattern, legit.

**Bottom line:** 1 true duplicate pair (drifting), 6 consolidations (findings 1–3 high confidence, 4–6 medium), estimated healthy corpus **~130–131 files from 138**. Zero-loss note: none of this loses normative content — merges reconcile, the split redistributes, and the shared pattern spec de-duplicates styling boilerplate. Consolidations filed in task-consolidate-duplicated-specs-per-audit (ordered by confidence).
