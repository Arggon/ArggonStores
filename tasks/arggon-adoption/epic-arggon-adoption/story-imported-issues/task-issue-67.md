---
type: task
status: done
id: task-issue-67
title: "issue #67: CI/security: address 3 high Dependabot vulnerabilities on default branch"
assignee: Arggon
branch: feat/task-issue-67
parent: story-imported-issues
labels: []
created: "2026-09-16"
updated: "2026-09-16"
issue: 67
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-67
---
GitHub flagged 3 high-severity vulnerabilities on the default branch when pushing #275's PR (see https://github.com/Arggon/ArggonStores/security/dependabot).

Likely solvable by bumping versions in `Directory.Packages.props` (central package management). Review impact on net10.0 targets.

Labels suggested: dependency-security, priority-high

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #67

## Acceptance

- [x] Identified the 3 high alerts: npm transitive deps in `src/blazor/ArggonStores.Web/package-lock.json` — #18 nanoid (< 3.3.18, CVSS4 8.2), #19/#20 browserslist (<= 4.28.6, CVSS3 7.5). Not NuGet — nothing to bump in `Directory.Packages.props`.
- [x] Added npm `overrides` in `src/blazor/ArggonStores.Web/package.json`: nanoid ^3.3.18, browserslist ^4.28.7, baseline-browser-mapping ^2.11.0 (alert #21, medium, cleared too).
- [x] Lockfile regenerated; `npm audit` reports 0 vulnerabilities; locked versions nanoid 3.3.18, browserslist 4.28.9, baseline-browser-mapping 2.11.21 (all >= first patched).
- [x] `dotnet build` (root slnx): 0 errors; `dotnet test tests/ArggonStores.Web.Tests`: 818/818 passed.
- [x] Note: `dev` already contained patched lockfile versions; alerts remain open because default branch `master` is behind `dev`. Alerts auto-close when master catches up.
