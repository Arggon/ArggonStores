---
type: bug
status: in_progress
id: bug-myorders-hard-load-still-stuck-after-session-restore
title: MyOrders hard load still stuck after session restore
assignee: Arggon
branch: fix/bug-myorders-hard-load-still-stuck-after-session-restore
parent: story-imported-issues
labels: [blazor, reliability]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T22:16:11.164Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-bug-myorders-hard-load-still-stuck-after-session-restore
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/bug-myorders-hard-load-still-stuck-after-session-restore.md
  Leaves live only under a story. id is the filename stem: bug-myorders-hard-load-still-stuck-after-session-restore.
  CLI `arggon create bug myorders-hard-load-still-stuck-after-session-restore` adds the bug- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# MyOrders hard load still stuck after session restore

## Context

<!-- What went wrong / how to reproduce. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-16 @Arggon
Origen: smoke E2E delegado post-merge de bug-issue-59 (PR #110 ya mergeado). Repro 4/4: hard load en /account/orders (y F5 in-place) → secuencia de red completa y correcta (antiforgery → POST /api/account/refresh 200 → /api/account/me 200 → GET /api/account/orders 200) pero el DOM queda en data-testid=orders-loading indefinidamente; sin errores de consola; SPA nav posterior funciona. El fix mergeado (suscripción OnChange + hasLoadedFirstPage) ejecuta el fetch pero el estado isLoading nunca re-renderiza en este path. Sospecha principal: el test bUnit de #110 renderiza MyOrders standalone y no la composición real CustomerAuthGate > MyOrders (el gate remonta/el orden de init difiere). Pasos del smoke: login de cliente → SPA OK → hard load → stuck. Screenshots /tmp/smoke-s2-*.png. Aceptación sugerida: test bUnit compuesto (gate+página) que reproduzca el hard-load, fix, y smoke repetido PASS.
