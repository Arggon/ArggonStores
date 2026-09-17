---
type: task
status: in_progress
id: task-sweep-stale-guest-order-tokens-from-localstorage
title: Sweep stale guest order tokens from localStorage
assignee: Arggon
branch: feat/task-sweep-stale-guest-order-tokens-from-localstorage
parent: story-imported-issues
labels: [blazor, reliability]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T04:58:16.452Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-sweep-stale-guest-order-tokens-from-localstorage
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-sweep-stale-guest-order-tokens-from-localstorage.md
  Leaves live only under a story. id is the filename stem: task-sweep-stale-guest-order-tokens-from-localstorage.
  CLI `arggon create task sweep-stale-guest-order-tokens-from-localstorage` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Sweep stale guest order tokens from localStorage

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] New order tokens are written as an envelope `{token, createdAt}` (ISO-8601) under the same `order_token_{orderId}` key (Storefront.HandleOrderCreated via OrderTokenStorage.ToStorageValue).
- [x] Storefront boot (OnInitializedAsync) sweeps stale envelope entries: `sweepStaleOrderTokens(maxAgeMs)` in wwwroot/js/storage.js, TTL = 7 days (OrderTokenStorage.RetentionDays). Sweep failure never breaks page load.
- [x] Legacy plain-token entries remain consumable on the payment-return path (OrderTokenStorage.ExtractToken handles both shapes); corrupt envelopes are treated as non-consumable (status lookup skipped). Sweep deliberately leaves timestamp-less (legacy/unparsable) entries in place — consumption removal handles them.
- [x] Unrelated localStorage keys untouched (sweep filters `order_token_` prefix; removeItem only fires for the exact consumed key).
- [x] `dotnet build` green at root; `dotnet test tests/ArggonStores.Web.Tests` green (1014 passed; one unrelated flake on first run, green on rerun).

## Notes

### 2026-09-16 @Arggon
Origen: review de PR #123 (task-issue-64). La remoción en consumo cubre tokens de órdenes cuyo retorno se visita; los tokens de órdenes nunca confirmadas (pago abandonado en Pending) persisten indefinidamente. Propuesta: envelope {token, createdAt} en localStorage + sweep al boot del storefront o en HandleOrderCreated (requiere nuevo interop de enumeración en wwwroot/js/storage.js y manejar el formato plano legacy).

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #162: envelope token+createdAt bajo la MISMA key (consumo y removeItem intactos), TTL 7 dias, sweep solo en boot del storefront (nunca bloquea la carga; fallos de interop tragados), legacy plain tokens consumibles y la sweep conservadora los deja. 7 tests. 1014/1014. Hallazgos archivados: test con nombre corrupto en StorefrontPaymentReturnTest (artefacto de #123) y el cache esttico del modulo LocalStorage que contamina tests (candidato a causa raiz de la familia de flakes - follow-up archivado).
