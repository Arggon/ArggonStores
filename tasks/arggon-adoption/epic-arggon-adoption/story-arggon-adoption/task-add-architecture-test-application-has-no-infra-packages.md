---
type: task
status: todo
id: task-add-architecture-test-application-has-no-infra-packages
title: "Add architecture test: Application has no infra packages"
parent: story-arggon-adoption
labels: [tests]
created: "2026-09-16"
updated: "2026-09-16"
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

- [ ] 

## Notes

### 2026-09-16 @Arggon
Origen: ola W11 (task-refactor-specs-w11-tests-quality, PR #99). `spec-application-dependency-isolation-006` exige que Application no referencie infraestructura, pero no hay gate automático: `tests/ArggonStores.Api.Tests/Build/SharedProjectTests.cs` solo escanea `ArggonStores.Shared.csproj`. Extender el scan a Application (y Domain) en el build-test.
