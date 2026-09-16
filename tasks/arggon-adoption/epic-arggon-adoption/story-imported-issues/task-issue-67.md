---
type: task
status: todo
id: task-issue-67
title: "issue #67: CI/security: address 3 high Dependabot vulnerabilities on default branch"
parent: story-imported-issues
labels: []
created: "2026-09-16"
updated: "2026-09-16"
issue: 67
---
GitHub flagged 3 high-severity vulnerabilities on the default branch when pushing #275's PR (see https://github.com/Arggon/ArggonStores/security/dependabot).

Likely solvable by bumping versions in `Directory.Packages.props` (central package management). Review impact on net10.0 targets.

Labels suggested: dependency-security, priority-high

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #67

### 2026-09-16 @Arggon
Review verdict (coordinator): CHANGE REQUESTED en PR #101 — diagnóstico correcto (las alertas viven en master, default branch, 428 commits detrás de dev; nothing-to-bump en NuGet, el fix es npm overrides + lockfile) pero el PR se abrió desde una rama basada en dev, arrastrando toda dev en la diff (>300 archivos). Fusionarlo promovería 428 commits a master: decisión de release que no corresponde a este ítem. Rework en curso: rama quirúrgica basada en master solo con package.json + package-lock.json, PR a master, #101 se cierra como superseded.
