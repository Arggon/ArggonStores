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

- [x] AGENTS.md documents `tests/ArggonStores.E2E.Tests` (project snapshot, standalone run command, gotcha covering what it is, fixture behavior — stack boot, API login + cash-shift open on fresh DBs, per-test Playwright traces) with a cross-reference to the concurrent-local runs pattern in `docs/engineering.md` (pattern not duplicated).
- [x] E2E is isolated from whole-solution `dotnet test`: every E2E test class tagged `[Trait("Category", "E2E")]`, `dotnet test --filter "Category!=E2E"` documented as the whole-solution command, and the suite is run deliberately standalone — matching how ci.yml already runs it in its dedicated `e2e` job (verified: ci.yml never runs the whole solution).
- [x] Verified: `--filter "Category!=E2E"` selects 0/11 E2E tests without booting the AppHost fixture; Web.Tests unaffected under the same filter (1406/1406 pass); full E2E suite green (11/11, 33s local, fresh DB volume); `dotnet format --verify-no-changes` clean.
- [x] `docs/engineering.md` updated in the same PR with the E2E standard (deliberate-run isolation rule); `arggon validate` green before each commit.

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #201 (task-evaluate-non-nullable-storeid). (1) AGENTS.md no lista tests/ArggonStores.E2E.Tests (Playwright + Aspire host) - documentarlo. (2) Las corridas E2E dentro del dotnet test de toda la solucion flanquean esperando el boot de Blazor WASM bajo carga (4/8 con suite concurrente, 6/8 sola) - evaluar excluir E2E de la corrida whole-solution (filtro/categoria) y correrlo en job separado, o documentar el stagger.

### 2026-09-18 @Arggon
Root cause real de los E2E fallando en base fresca (corrige la teoria de carga de este task): Checkout.razor no renderiza #pos-cart sin turno de caja abierto (overlay de onboarding del redesign #255), y el fixture no abre turno. En base fresca (CI, o volumen de datos nuevo) SignInViaApiAsync espera #pos-cart que nunca existe -> CashCheckout_CompletesSale y ScanBarcode_AddsProductToCart fallan deterministicamente desde #255 (09-05). Paso desapercibido porque el e2e de CI solo corrio sobre branches basadas en master, y los volumenes locales de dev llevan un turno abierto heredado. Fix en el PR de merge a ArggonStores (branch merge/arggon-manager-migration, commit 3cad7017): SignInViaApiAsync abre turno por API (GET current-shift -> 404 -> POST start-shift). 8/8 local sobre base con turno cerrado. La documentacion en AGENTS.md y aislar el e2e de la corrida whole-solution siguen pendientes (flakes de boot WASM bajo carga).

### 2026-09-19 @Arggon
Both pending parts landed (branch feat/task-document-e2e-suite-in-agentsmd-and-isolate-runs, PR to dev). (1) Documentation: AGENTS.md now lists tests/ArggonStores.E2E.Tests (snapshot + commands + gotcha: what the suite is, E2EAppHostFixture behavior — Aspire stack boot with pos health wait, API sign-in that opens the cash shift on fresh DBs, per-test Playwright traces under playwright-traces/, CI uploads on failure only, Docker + chromium prerequisites), cross-referencing the concurrent-local runs pattern in docs/engineering.md without duplicating it; engineering.md gained the matching E2E standard in Testing expectations. (2) Isolation: chose the low-friction Trait route — every E2E test class now carries [Trait("Category", "E2E")] and the whole-solution command is dotnet test --filter "Category!=E2E"; no new runsettings (one would have to duplicate the coverlet collector config, and CLI --filter composes with any runsettings), coverlet.runsettings/concurrent-local.runsettings untouched. Verified ci.yml never runs the whole solution (ci job runs Api.Tests + Web.Tests only; E2E has its own dedicated job), so this is a local-flow fix only. Evidence: filter selects 0/11 E2E tests without booting the fixture; Web.Tests unaffected under the same filter (1406/1406); full E2E suite green 11/11 in 33s on a fresh DB volume (confirms the 09-18 SignInViaApiAsync shift-open fix holds); dotnet format --verify-no-changes clean; arggon validate ok.

### 2026-09-19 @Arggon
Review verdict (coordinator): APPROVED. PR #469 — Trait Category=E2E + filtro Category!=E2E documentado: decision correcta con verificacion (ci.yml nunca corre la solucion completa → problema puramente local; el filtro compone con cualquier runsettings sin duplicar config de coverage; runsettings existentes intactos); documentacion del fixture con el detalle del turno por API en base fresca; verificado 0/11 con filtro, 1406/1406 Web, E2E 11/11 en volumen fresco (re-confirma el fix del turno); estandar 'E2E is deliberate' en engineering.md. Mergeado en dev.
