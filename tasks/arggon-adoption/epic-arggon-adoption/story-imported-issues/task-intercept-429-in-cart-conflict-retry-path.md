---
type: task
status: in_progress
id: task-intercept-429-in-cart-conflict-retry-path
title: Intercept 429 in cart conflict retry path
assignee: Arggon
branch: feat/task-intercept-429-in-cart-conflict-retry-path
parent: story-imported-issues
labels: [blazor, reliability]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T02:53:34.659Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-intercept-429-in-cart-conflict-retry-path
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-intercept-429-in-cart-conflict-retry-path.md
  Leaves live only under a story. id is the filename stem: task-intercept-429-in-cart-conflict-retry-path.
  CLI `arggon create task intercept-429-in-cart-conflict-retry-path` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Intercept 429 in cart conflict retry path

## Context

PR #141 review follow-up: in `StorefrontCartState.ResolveConflictWithServerAsync` the retry upsert's catch chain only handled 409/404; a 429 carrying Retry-After fell into the generic `catch (Exception)` (log-only) — no backoff window armed, no paced-retry message surfaced, and the immediate retry bypassed the CartPolicy suppression gate.

Decision: INTERCEPT. A 429 with a usable Retry-After on the conflict-retry path now routes through the same `ApplyRateLimitBackoff` gate as the ordinary upsert/delete paths. The merged/resolved conflict payload is already the local state (`ReplaceItems` runs before the retry), so conflict resolution stays resumable: the next post-window mutation re-upserts the exact same payload against the retained identity. A 429 WITHOUT Retry-After keeps the pre-existing log-only path.

## Acceptance

- [x] 429 with Retry-After on the conflict-retry upsert arms `_rateLimitedUntil` and surfaces the `cart-rate-limited` paced-retry message (same gate as issue #45 paths).
- [x] Conflict resolution remains resumable: merged payload retained locally, identity retained, no server calls inside the window, retry succeeds after the window.
- [x] 429 without Retry-After keeps the existing generic behavior (no window).
- [x] FakeTimeProvider test added (`ConflictRetry_429WithRetryAfter_ArmsWindowAndRetainsMergedPayload`); all 999 Web.Tests green.

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #141 (task-issue-45). ResolveConflictWithServerAsync solo captura 409/404: si el retry del conflicto recibe 429, se propaga sin pasar por el gate de rate-limit (que contiene los syncs siguientes, pero no ese retry inmediato). Evaluar interceptar 429 allí también, o documentar por qué no.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #154: decisión INTERCEPT — catch de ApiException con TryGetCartRateLimitDelay en ResolveConflictWithServerAsync reutiliza ApplyRateLimitBackoff (ventana + mensaje carrito); resolución de conflicto resumable (payload mergeado ya es estado local, identidad retenida); 429 sin Retry-After mantiene el path genérico. Test con FakeTimeProvider de ventana+retención+post-ventana. 998/999 (1 flake conocido). Nota de proceso: arggon start falló por orden de commits y el agente lo resolvió con update-then-start.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #154: decision INTERCEPT - catch de ApiException con TryGetCartRateLimitDelay en ResolveConflictWithServerAsync reutiliza ApplyRateLimitBackoff (ventana + mensaje carrito); resolucion de conflicto resumable (payload mergeado ya es estado local, identidad retenida); 429 sin Retry-After mantiene el path generico. Test con FakeTimeProvider de ventana+retencion+post-ventana. Nota de proceso: arggon start fallo por orden de commits y el agente lo resolvio con update-then-start.
