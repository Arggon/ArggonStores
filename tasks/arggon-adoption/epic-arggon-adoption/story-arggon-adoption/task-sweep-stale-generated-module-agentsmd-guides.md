---
type: task
status: in_progress
id: task-sweep-stale-generated-module-agentsmd-guides
title: Sweep stale generated module AGENTS.md guides
assignee: Arggon
branch: feat/task-sweep-stale-generated-module-agentsmd-guides
parent: story-arggon-adoption
labels: [documentation]
created: "2026-09-17"
updated: "2026-09-19"
claimed_at: "2026-09-19T16:33:23.457Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-sweep-stale-generated-module-agentsmd-guides
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-sweep-stale-generated-module-agentsmd-guides.md
  Leaves live only under a story. id is the filename stem: task-sweep-stale-generated-module-agentsmd-guides.
  CLI `arggon create task sweep-stale-generated-module-agentsmd-guides` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Sweep stale generated module AGENTS.md guides

## Context

After the ArggonManager migration and the later repo refactor (slnx move,
Aspire/ relocation, Application feature-folder restructure, repository pattern,
bUnit suite), several guide docs kept stale claims: paths that no longer exist
(`src/api/AppHost`, `src/api/ArggonStores.sln`), fixed anti-patterns still
listed as current (Application→Infrastructure reference, "No CI"), and counts
from a previous layout. Same class of defect as the dotnet-tools-manifest
claim fixed in PR #461. `arggon doctor --json` reports the authoritative
provenance inventory; the per-module AGENTS.md guides (not arggon-managed)
were swept by verifying every checkable claim against the tree.

## Acceptance

- [x] `arggon doctor --json` inventory read before changes: 15 managed,
      12 acknowledged / 3 acknowledgedDrifted (AGENTS.md, docs/deploy.md,
      docs/runbooks/README.md), 0 untouched/modified/stale/missing,
      8 outdated (all adopter-customized docs diverging from the generic
      current templates — permanent, justified drift; regeneration is
      forbidden on acknowledged docs).
- [x] Every false or stale claim found was corrected surgically — no
      adopter content overwritten, no regeneration:
      root `AGENTS.md` ("No CI" → real ci.yml gates; "README still shows
      pre-refactor paths" dropped — README was already fixed; `arggon
      validate` not claimed to run in CI), `docs/convention.md` (validate
      runs pre-commit/CI claim corrected), `ARCHITECTURE.md` ("not README's
      older paths" parenthetical dropped; stale-module-guides note replaced
      by root-docs-precedence rule; E2E suite added to code map).
- [x] Stale module guides rewritten to verified reality:
      `src/api/AGENTS.md` (aspire/ + slnx layout, feature folders, 13
      controllers, Domain abstractions + Infrastructure repositories,
      fixed anti-patterns removed, corrected commands),
      `src/api/ArggonStores.Application/AGENTS.md` (13 feature folders,
      no Infrastructure refs, interface-per-service),
      `src/blazor/AGENTS.md` (27 pages, 52 components, 51+38 services,
      Models/ = Common.cs only, "No bUnit tests" removed, updated counts),
      `src/blazor/ArggonStores.Web/Services/AGENTS.md` (51 services + 38
      Abstractions interfaces, PosCartState/StorefrontCartState, hub clients).
- [x] Current guides verified claim-by-claim and left untouched:
      `tests/ArggonStores.Api.Tests/AGENTS.md`,
      `src/blazor/ArggonStores.Web/Components/AGENTS.md`; also verified the
      remaining arggon-managed docs (docs/engineering.md, docs/deploy.md,
      docs/tracking.md, CHANGELOG.md, docs/runbooks/README.md, CLAUDE.md,
      SECURITY.md, SUPPORT.md, copilot-instructions.md, skills, .mcp.json)
      — claims check against the tree.
- [x] `arggon validate --json` → `ok:true`, zero errors/warnings; post-change
      `arggon doctor --json`: stale 0, outdated 8 (unchanged — justified
      adopter-owned divergence), acknowledgedDrifted 5 (3 previous + the 3
      manually corrected managed docs; AGENTS.md was already drifted) —
      re-baseline with `arggon adopt --ack` after merge if desired.
- [x] Known-false-claim pattern from PR #461 swept across all generated
      docs; no other manifest/tooling/path falsehoods remain.

## Notes

- Out of scope (owned by tracked item `task-document-e2e-suite-in-agentsmd-and-isolate-runs`,
  todo): documenting `tests/ArggonStores.E2E.Tests` in the root AGENTS.md
  tests bullet. ARCHITECTURE.md's code map now lists it.
- ci.yml triggers only on `master` PRs/pushes; feature PRs target `dev`,
  so the root AGENTS.md now says feature-branch gates run locally.

### 2026-09-19 @Arggon
Sweep complete. Doctor before: 15 managed, 12 acked / 3 ackedDrifted (AGENTS.md, docs/deploy.md, docs/runbooks/README.md), 0 untouched/modified/stale, 8 outdated. All 8 outdated are adopter-customized acknowledged docs (generic current template can never match them) — remaining drift justified, regeneration forbidden; untouched=0 so no silent-regen candidates. Treatment applied: manual corrections in PR only. Fixed false claims: AGENTS.md 'No CI' (ci.yml gates build/tests/coverage/format/E2E + deploy of master; triggers only on master PRs/pushes), 'README still shows pre-refactor paths' (README fixed long ago), 'validate green in CI' (CI does not run arggon validate); docs/convention.md 'run in pre-commit and CI' (pre-commit runs dotnet format, not validate); ARCHITECTURE.md 'not README's older paths' + 'module AGENTS.md are stale' note (now refreshed; root-docs precedence kept). Rewrote 4 stale module guides to verified reality: src/api (aspire/+slnx, feature folders, 13 controllers, repos in Infrastructure, fixed anti-patterns removed), src/api/ArggonStores.Application (13 feature folders, no Infra refs), src/blazor (27 pages/52 components/51+38 services, Models/=Common.cs only, 'No bUnit tests' removed), Web/Services (51+38, PosCartState/StorefrontCartState, hub clients). Verified claim-by-claim and left untouched: tests/ArggonStores.Api.Tests + Web/Components guides, docs/engineering.md, docs/deploy.md, docs/tracking.md, CHANGELOG, runbooks README, CLAUDE/SECURITY/SUPPORT/copilot/skills/.mcp.json. Post: validate ok:true; doctor stale 0, outdated 8 (justified), ackedDrifted 5 (AGENTS.md already drifted + the 3 corrected managed docs) — consider 'arggon adopt --ack' after merge to re-baseline. Out of scope: E2E suite in AGENTS.md tests bullet belongs to task-document-e2e-suite-in-agentsmd-and-isolate-runs (todo).

### 2026-09-19 @Arggon
Review verdict (coordinator): APPROVED. PR #465 — sweep quirúrgico verificado (nada regenerado: 0 untouched, los acknowledged son adopter-owned por convención); correcciones de claims falsos en AGENTS.md/convention/ARCHITECTURE (misma clase que el fix del manifest de #461) + 6 guías de módulo reescritas a realidad claim-por-claim; verificación positiva de las intactas documentada. Nota sobre su recomendación post-merge: 'arggon adopt --ack' no existe (adopt crea la tarea de adopción); el estado acknowledgedDrifted del doctor es informativo por diseño para docs adopter-owned — sin acción. El bullet E2E de AGENTS.md correctamente dejado para task-document-e2e-suite. Mergeado en dev.
