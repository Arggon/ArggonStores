---
type: task
status: in_progress
id: task-document-e2e-suite-in-agentsmd-and-isolate-runs
title: Document E2E suite in AGENTS.md and isolate runs
assignee: Arggon
branch: feat/task-document-e2e-suite-in-agentsmd-and-isolate-runs
parent: story-arggon-adoption
labels: [tests, documentation]
created: "2026-09-17"
updated: "2026-09-19"
claimed_at: "2026-09-19T17:12:52.699Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-document-e2e-suite-in-agentsmd-and-isolate-runs
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-document-e2e-suite-in-agentsmd-and-isolate-runs.md
  Leaves live only under a story. id is the filename stem: task-document-e2e-suite-in-agentsmd-and-isolate-runs.
  CLI `arggon create task document-e2e-suite-in-agentsmd-and-isolate-runs` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Document E2E suite in AGENTS.md and isolate runs

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #201 (task-evaluate-non-nullable-storeid). (1) AGENTS.md no lista tests/ArggonStores.E2E.Tests (Playwright + Aspire host) - documentarlo. (2) Las corridas E2E dentro del dotnet test de toda la solucion flanquean esperando el boot de Blazor WASM bajo carga (4/8 con suite concurrente, 6/8 sola) - evaluar excluir E2E de la corrida whole-solution (filtro/categoria) y correrlo en job separado, o documentar el stagger.

### 2026-09-18 @Arggon
Root cause real de los E2E fallando en base fresca (corrige la teoria de carga de este task): Checkout.razor no renderiza #pos-cart sin turno de caja abierto (overlay de onboarding del redesign #255), y el fixture no abre turno. En base fresca (CI, o volumen de datos nuevo) SignInViaApiAsync espera #pos-cart que nunca existe -> CashCheckout_CompletesSale y ScanBarcode_AddsProductToCart fallan deterministicamente desde #255 (09-05). Paso desapercibido porque el e2e de CI solo corrio sobre branches basadas en master, y los volumenes locales de dev llevan un turno abierto heredado. Fix en el PR de merge a ArggonStores (branch merge/arggon-manager-migration, commit 3cad7017): SignInViaApiAsync abre turno por API (GET current-shift -> 404 -> POST start-shift). 8/8 local sobre base con turno cerrado. La documentacion en AGENTS.md y aislar el e2e de la corrida whole-solution siguen pendientes (flakes de boot WASM bajo carga).
