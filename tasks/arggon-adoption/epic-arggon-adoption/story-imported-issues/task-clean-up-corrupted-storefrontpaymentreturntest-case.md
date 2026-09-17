---
type: task
status: in_progress
id: task-clean-up-corrupted-storefrontpaymentreturntest-case
title: Clean up corrupted StorefrontPaymentReturnTest case
assignee: Arggon
branch: feat/task-clean-up-corrupted-storefrontpaymentreturntest-case
parent: story-imported-issues
labels: [tests, cleanup]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T12:49:57.182Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-clean-up-corrupted-storefrontpaymentreturntest-case
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-clean-up-corrupted-storefrontpaymentreturntest-case.md
  Leaves live only under a story. id is the filename stem: task-clean-up-corrupted-storefrontpaymentreturntest-case.
  CLI `arggon create task clean-up-corrupted-storefrontpaymentreturntest-case` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Clean up corrupted StorefrontPaymentReturnTest case

## Context

Flagged in the PR #162 review (task-sweep-stale-guest-order-tokens): the
`SimilarlyNamedQueryParams_DoNotTriggerPaymentReturnState` test in
`tests/ArggonStores.Web.Tests/Pages/StorefrontPaymentReturnTest.cs` (~lines
112–130 at the time) looked corrupted — a lookalike `foo_orderId` param mixed
with the exact `paymentStatus` param, and a stray duplicated assertion. PR #123
was suspected as the editing artifact.

## Acceptance

- [x] Corruption identified: the test URL `/?foo_orderId=abc-123&paymentStatus=approved` mixes a lookalike key with the exact `paymentStatus` key (contradicting the test name and the spec scenario), and `Assert.Contains("Manzanas", ...)` appeared twice. Not a PR #123 artifact — the test is byte-identical since PR #332 (5baa937c) created it.
- [x] Intent determined: spec-storefront-payment-return-123, requirement "Payment return detection from query parameters", scenario "Lookalike parameter key does not match" (`?foo_orderId=abc-123` must NOT enter the payment-return state); not covered by any other test (all others use exact keys).
- [x] Test rewritten as a `[Theory]` covering three lookalike combinations (spec scenario verbatim, both keys lookalike, lookalike beside the exact `paymentStatus`), each asserting the catalog renders, the URL is untouched, and no order-status fetch happens.
- [x] Verify: `dotnet test tests/ArggonStores.Web.Tests` — all green (StorefrontPaymentReturnTest: 12/12 passed).

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #162 (task-sweep-stale-guest-order-tokens). StorefrontPaymentReturnTest ~lineas 124-141: test con nombre/URL corruptos (foo_orderId, literal suelto en SimilarlyNamedQueryParams_DoNotTriggerPaymentReturnState) - probable artefacto de edicion de PR #123. Verificar que escenario cubria y reescribirlo limpio (o eliminarlo si esta cubierto por otro test).

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #181: desprobaron la hipotesis de procedencia (el test es byte-identico desde PR #332, no artefacto de #123); la corrupcion real: mezclaba key lookalike con paymentStatus EXACTO (pasaba por la razon equivocada), literal duplicado, y no cubria el caso both-lookalike que si atraparia el bug historico. Reescrito como Theory de 3 casos alineada al escenario del spec 123. 1068/1068. Hallazgo ops: dos corridas simultaneas de dotnet test de Web.Tests se cuelgan el testhost (~20min) - escalonar suites entre agentes.
