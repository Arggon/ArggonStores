---
type: task
status: in_progress
id: task-track-and-gitignore-the-lscache-language-cache
title: Track and gitignore the lscache language cache
assignee: Arggon
branch: feat/task-track-and-gitignore-the-lscache-language-cache
parent: story-arggon-adoption
labels: [cleanup]
created: "2026-09-17"
updated: "2026-09-19"
claimed_at: "2026-09-19T16:19:42.211Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-track-and-gitignore-the-lscache-language-cache
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-track-and-gitignore-the-lscache-language-cache.md
  Leaves live only under a story. id is the filename stem: task-track-and-gitignore-the-lscache-language-cache.
  CLI `arggon create task track-and-gitignore-the-lscache-language-cache` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Track and gitignore the lscache language cache

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] `*.lscache` está en `.gitignore` (sección `# .NET`, línea 8; patrón preexistente desde 2cdd499c) y `git check-ignore -v` lo confirma
- [x] Los 5 `*.csproj.lscache` trackeados fueron untrackeados con `git rm --cached` (Api, Application, Domain, Infrastructure, Web) — no solo el de Blazor del reporte original
- [x] Los archivos siguen en disco; `git ls-files` ya no lista ningún `*.lscache`
- [x] Sin cambios de código — build/test no requeridos (cambio solo en el índice de git)

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #198 (task-issue-24). src/blazor/ArggonStores.Web/ArggonStores.Web.csproj.lscache (cache del language service de C# Dev Kit) esta trackeada en git. Agregar a .gitignore y git rm --cached. Menor.

### 2026-09-19 @Arggon
Ejecutado en worktree (branch feat/task-track-and-gitignore-the-lscache-language-cache).

Hallazgos:
- El patrón *.lscache YA estaba en .gitignore (línea 8, sección # .NET, commit 2cdd499c); los archivos seguían trackeados porque .gitignore no afecta archivos ya trackeados. La corrección fue solo git rm --cached, sin tocar .gitignore.
- No era solo el de Blazor: había 5 untrackeados (Api, Application, Domain, Infrastructure, Web).

Verificación: git status muestra las 5 remociones staged/commiteadas; los archivos siguen en disco; git check-ignore -v confirma .gitignore:8:*.lscache; git ls-files ya no lista ningún *.lscache.

Build/test no requeridos: cambio solo en el índice de git, cero líneas de código. Acceptance tiqueada con criterios reales.

### 2026-09-19 @Arggon
Review verdict (coordinator): APPROVED. PR #457 — hallazgo correcto: el patrón *.lscache ya existía en .gitignore; el bug real era que git no aplica ignore a archivos ya trackeados → untracking de los 5 .csproj.lscache (4 más además del reportado); check-ignore verificado; sin cambios de código. Mergeado en dev.
