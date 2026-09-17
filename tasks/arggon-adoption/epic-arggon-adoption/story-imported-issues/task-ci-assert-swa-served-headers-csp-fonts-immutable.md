---
type: task
status: in_progress
id: task-ci-assert-swa-served-headers-csp-fonts-immutable
title: "CI: assert SWA served headers (CSP, fonts immutable)"
assignee: Arggon
branch: feat/task-ci-assert-swa-served-headers-csp-fonts-immutable
parent: story-imported-issues
labels: [infrastructure, security]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T07:47:03.464Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-ci-assert-swa-served-headers-csp-fonts-immutable
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-ci-assert-swa-served-headers-csp-fonts-immutable.md
  Leaves live only under a story. id is the filename stem: task-ci-assert-swa-served-headers-csp-fonts-immutable.
  CLI `arggon create task ci-assert-swa-served-headers-csp-fonts-immutable` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# CI: assert SWA served headers (CSP, fonts immutable)

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-16 @Arggon
Origen: review de PR #125 (task-issue-23). Hoy la CSP solo se verifica con el emulador SWA manualmente. Agregar aserción en CI sobre la respuesta servida del SWA (/ → header Content-Security-Policy completo; /fonts/* → Cache-Control immutable), espejando los pasos del smoke del PR. Opción relacionada: CI ya escribe appsettings.Production.json en deploy — podría también reescribir la CSP con el FQDN exacto de la API para eliminar el wildcard *.azurecontainerapps.io si se considera muy amplio.
