---
type: task
status: in_progress
id: task-pin-or-upgrade-global-dotnet-ef-tool-version
title: Pin or upgrade global dotnet-ef tool version
assignee: Arggon
branch: feat/task-pin-or-upgrade-global-dotnet-ef-tool-version
parent: story-arggon-adoption
labels: [infrastructure]
created: "2026-09-17"
updated: "2026-09-19"
claimed_at: "2026-09-19T16:19:39.770Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-pin-or-upgrade-global-dotnet-ef-tool-version
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-pin-or-upgrade-global-dotnet-ef-tool-version.md
  Leaves live only under a story. id is the filename stem: task-pin-or-upgrade-global-dotnet-ef-tool-version.
  CLI `arggon create task pin-or-upgrade-global-dotnet-ef-tool-version` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Pin or upgrade global dotnet-ef tool version

## Context

Review de PR #214: la herramienta `dotnet ef` efectiva dentro del repo (10.0.8, definida por el manifest `.config/dotnet-tools.json` que existía desde PR #45 y que tapa al tool global dentro del árbol) era más vieja que el runtime EF Core de los proyectos (10.0.11 en `Directory.Packages.props`) → warning en cada invocación. Docs (AGENTS.md, `docs/playbooks/dotnet.md`) afirmaban erróneamente que no había manifest.

## Acceptance

- [x] `dotnet-ef` alineado a la línea EF Core del repo (10.0.11): manifest `.config/dotnet-tools.json` 10.0.8 → 10.0.11 + `dotnet tool restore` verificado; tool global de la máquina ya estaba en 10.0.11
- [x] `dotnet ef migrations list --project src/api/ArggonStores.Infrastructure --no-connect` corre sin warning (evidencia antes/después en comment; no aplica migraciones ni toca la BD)
- [x] AGENTS.md documenta el pin del manifest (10.0.11), `dotnet tool restore` por clone y la regla de alinear con `Directory.Packages.props`; corregido el statement falso "no hay manifest"
- [x] `docs/playbooks/dotnet.md` corregido en la misma dirección

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #214 (task-evaluate-non-nullable-storeid). El dotnet ef global (10.0.8) es mas viejo que el SDK runtime (10.0.11) - warning en cada invocacion. Pinneear/actualizar la herramienta global y documentar la version esperada en AGENTS.md (que ya documenta que ef requiere instalacion global).
