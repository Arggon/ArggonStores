---
type: task
status: in_progress
id: task-update-stale-components-agentsmd-guide
title: Update stale Components AGENTS.md guide
assignee: Arggon
branch: feat/task-update-stale-components-agentsmd-guide
parent: story-arggon-adoption
labels: [documentation]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T23:43:29.081Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-update-stale-components-agentsmd-guide
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-update-stale-components-agentsmd-guide.md
  Leaves live only under a story. id is the filename stem: task-update-stale-components-agentsmd-guide.
  CLI `arggon create task update-stale-components-agentsmd-guide` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Update stale Components AGENTS.md guide

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] Components/AGENTS.md reflects the audited reality: 52 `.razor` / 20 `.razor.cs` (all 1:1 pairs; per-folder breakdown in STRUCTURE) — the "only 2 components use code-behind" and "Files: 17" claims are gone; a CODE-BEHIND GUIDANCE section states when/why code-behind is used (state subscriptions, TimeProvider-driven timers, JS interop, testable seams) and warns against empty placeholder partials.
- [x] bUnit testing convention documented: tests mirror the component tree (`tests/ArggonStores.Web.Tests/Components/` + `Components/UI/`), `BunitContext` base + `Services.Add*` DI wiring, deterministic time via `Services.AddTimeProvider(fakeTimeProvider)` + `Advance(...)`, `WaitForAssertion`/`WaitForState` after async triggers, `data-testid` stable selectors (never icon/copy text), invariant culture, `CultureSensitiveCollection` for culture-mutating tests.
- [x] Specs and docs are referenced, not duplicated: `spec-bunit-component-tests-019`, `spec-test-suite-determinism-129` (no-text-locators rule), `spec-storefront-test-fixtures-125`, DESIGN.md, `docs/engineering.md`.
- [x] Stale/false claims corrected: `IJSInProcessRuntime` (no longer used — async `IJSRuntime` module imports), removed `NumericKeypad` from the tree, "No bUnit tests" anti-pattern replaced with the real current anti-patterns (text locators, immediate asserts, wall-clock timers, splat bypass, untested primitives, hand-rolled modals, empty partials).
- [x] DOCS-ONLY: no production code changes; `dotnet build` green at root; `arggon validate --json` and `arggon spec validate` both `ok:true` before commit.

## Notes

### 2026-09-17 @Arggon
DECISION + alcance (coordinator): actualizar la guia stale. Auditoria ya recolectada (agente de re-dispatch): Components tiene 52 .razor / 20 .razor.cs (todos pares) - root 26/6, UI 12/4, Storefront 7/6, Inventory 5/4, Account 1/0, ErrorHandling 1/0 (el claim de 'solo 2 con code-behind' esta stale por 10x); tests/ArggonStores.Web.Tests/Components tiene 34 archivos de test + subcarpeta UI. Referencias (no duplicar): spec-bunit-component-tests-019, spec-test-suite-determinism-129 (no text locators), spec-storefront-test-fixtures-125, DESIGN.md, engineering.md.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #220: guia reescrita con auditoria verificada en arbol (52 razor / 20 pares code-behind 1:1 por carpeta; el claim viejo de 'solo 2' estaba stale por 10x y hasta su conteo de epoca era erroneo); secciones nuevas: guia de code-behind (cuando/por que + anti-patron de partials vacios), TESTING (mirror-tree, BunitContext, tiempo determinista, data-testid, fixtures - como punteros a specs sin duplicar), convenciones/anti-paterns actualizadas (IJSInProcessRuntime falso corregido; NumericKeypad ya no existe en el arbol). Docs-only, gates ok.
