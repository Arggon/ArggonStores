---
type: bug
status: in_progress
id: bug-debouncedsearch-bunit-test-is-flaky-under-load
title: DebouncedSearch bUnit test is flaky under load
assignee: Arggon
branch: fix/bug-debouncedsearch-bunit-test-is-flaky-under-load
parent: story-imported-issues
labels: [tests]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T02:53:32.854Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-bug-debouncedsearch-bunit-test-is-flaky-under-load
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/bug-debouncedsearch-bunit-test-is-flaky-under-load.md
  Leaves live only under a story. id is the filename stem: bug-debouncedsearch-bunit-test-is-flaky-under-load.
  CLI `arggon create bug debouncedsearch-bunit-test-is-flaky-under-load` adds the bug- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# DebouncedSearch bUnit test is flaky under load

## Context

<!-- What went wrong / how to reproduce. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: 4 observaciones independientes del mismo test (DebouncedSearch_RapidKeystrokes_FiresSingleLoadAfterQuietPeriod, mergeado en PR #140/task-issue-56): falló en corrida completa del worktree de PR #143, en suites de los agentes de PRs #146/#148 (uno lo verificó fallando en dev baseline), y 1/3 en aislamiento sobre dev limpio (timeout de 5s; luego pasa 2/2). Síntoma: WaitFor/timeout de 5s pierde la carrera con la continuación asíncrona del Task.Delay bajo carga. Sospecha: el patrón de polling no determinista con reloj fake; el propio agente de #140 documentó que la continuación es asíncrona y usó WaitUntilAsync en otros asserts. Aceptación: test verde en 10/10 corridas completas (o rediseño determinista del timing).
