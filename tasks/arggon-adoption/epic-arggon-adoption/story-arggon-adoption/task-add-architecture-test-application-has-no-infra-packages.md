---
type: task
status: in_progress
id: task-add-architecture-test-application-has-no-infra-packages
title: "Add architecture test: Application has no infra packages"
assignee: Arggon
branch: feat/task-add-architecture-test-application-has-no-infra-packages
parent: story-arggon-adoption
labels: [tests]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T23:59:57.405Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-add-architecture-test-application-has-no-infra-packages
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-add-architecture-test-application-has-no-infra-packages.md
  Leaves live only under a story. id is the filename stem: task-add-architecture-test-application-has-no-infra-packages.
  CLI `arggon create task add-architecture-test-application-has-no-infra-packages` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Add architecture test: Application has no infra packages

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] Automated test enforces that `ArggonStores.Application` has no Infrastructure/Api project references and no infra-flavored NuGet packages (Aspire, Npgsql, etc.): `tests/ArggonStores.Api.Tests/Build/ArchitectureProjectTests.cs` (`Application_DoesNotReferenceInfrastructureOrApi`)
- [x] `ArggonStores.Domain` covered: must not reference Application/Infrastructure/Api projects or any NuGet package (`Domain_DoesNotReferenceOtherLayers`)
- [x] Red-check performed: temporary `Npgsql` PackageReference in Application made the test fail with a clear message naming the violating reference; reverted
- [x] `dotnet build` green at root; full `dotnet test tests/ArggonStores.Api.Tests` green (1012 passed)

## Notes

### 2026-09-16 @Arggon
Origen: ola W11 (task-refactor-specs-w11-tests-quality, PR #99). `spec-application-dependency-isolation-006` exige que Application no referencie infraestructura, pero no hay gate automático: `tests/ArggonStores.Api.Tests/Build/SharedProjectTests.cs` solo escanea `ArggonStores.Shared.csproj`. Extender el scan a Application (y Domain) en el build-test.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #130: tests sin dependencias nuevas (scan XML de csprojs, extensión del patrón SharedProjectTests) — Application sin refs a Infrastructure/Api (proyecto ni paquetes con marcadores Aspire/Npgsql) y Domain sin refs a nada. Red-check honesto: violación de ProjectReference la bloquea MSBuild por circularidad (hallazgo); con PackageReference Npgsql el test falla con mensaje claro. Valor real: gate de package-refs + guard legible.
