---
type: task
status: todo
id: task-document-e2e-suite-in-agentsmd-and-isolate-runs
title: Document E2E suite in AGENTS.md and isolate runs
parent: story-arggon-adoption
labels: [tests, documentation]
created: "2026-09-17"
updated: "2026-09-17"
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
