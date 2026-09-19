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

### 2026-09-19 @Arggon
Ejecutado. Hallazgo clave: el problema NO era el tool global (ya estaba en 10.0.11 en esta maquina) sino el manifest .config/dotnet-tools.json (existente y trackeado desde PR #45) que pineaba 10.0.8 y TAPA al global dentro del arbol del repo. Fix in-repo: bump del manifest 10.0.8 -> 10.0.11 (alineado a Microsoft.EntityFrameworkCore 10.0.11 de Directory.Packages.props) + dotnet tool restore. Evidencia: ANTES 'dotnet ef migrations list' imprimia 'The Entity Framework tools version 10.0.8 is older than that of the runtime 10.0.11'; DESPUES la misma invocacion (--no-connect, no toca BD, no aplica migraciones) lista 20 migraciones con cero warnings y 'dotnet ef --version' = 10.0.11. Docs corregidos: AGENTS.md decia 'no dotnet-tools.json manifest: dotnet ef requires a globally installed tool' (falso desde PR #45) — ahora documenta el pin, 'dotnet tool restore' por clone y la regla de bump conjunto con Directory.Packages.props; docs/playbooks/dotnet.md corregido igual. Decision global-vs-manifest: el manifest ya existia y es superior (viaja con el repo, cada worktree/maquina obtiene la version pineada via restore); el global queda como fallback para usos fuera del arbol (ya en 10.0.11, sin cambio necesario). Nota: NuGet ofrece 10.0.12 de dotnet-ef pero se mantiene 10.0.11 para alinear exactamente con la linea EF Core del repo; cuando suban los paquetes EF Core, bump conjunto del manifest.

### 2026-09-19 @Arggon
Review verdict (coordinator): APPROVED. PR #461 — diagnóstico original del item corregido con evidencia (el tool global ya estaba en 10.0.11; el culpable era el manifest in-repo .config/dotnet-tools.json pineando 10.0.8 desde PR #45, que sombrea al global dentro del arbol); decision manifest-vs-global correcta (el manifest ya era la fuente in-repo y resuelve el problema original de divergencia por maquina); docs corregidos en AGENTS.md + playbook con la regla de bump conjunto; verificado migrations list --no-connect sin warnings. Mergeado en dev.
