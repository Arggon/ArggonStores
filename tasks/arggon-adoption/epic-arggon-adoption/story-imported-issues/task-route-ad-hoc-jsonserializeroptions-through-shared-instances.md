---
type: task
status: in_progress
id: task-route-ad-hoc-jsonserializeroptions-through-shared-instances
title: Route ad-hoc JsonSerializerOptions through shared instances
assignee: Arggon
branch: feat/task-route-ad-hoc-jsonserializeroptions-through-shared-instances
parent: story-imported-issues
labels: [blazor, refactor]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T21:16:50.806Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-route-ad-hoc-jsonserializeroptions-through-shared-instances
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-route-ad-hoc-jsonserializeroptions-through-shared-instances.md
  Leaves live only under a story. id is the filename stem: task-route-ad-hoc-jsonserializeroptions-through-shared-instances.
  CLI `arggon create task route-ad-hoc-jsonserializeroptions-through-shared-instances` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Route ad-hoc JsonSerializerOptions through shared instances

## Context

PR #151 introduced `Web/Serialization/ClientJsonSerializerOptions.cs` as the single
source of truth for the Blazor client's wire JSON options; two ad-hoc
`JsonSerializerOptions` spots remained outside it.

## Acceptance

- [x] `Web/Models/Common.cs` (`ApiException` ProblemDetails deserialization) uses `ClientJsonSerializerOptions.Default` — the lowercase `type`/`title`/`detail` detection gate already restricts reachable bodies to camelCase, so the shared camelCase policy binds identically (the old ad-hoc `PropertyNameCaseInsensitive` was unreachable tolerance).
- [x] `Services/AuthState.cs` boot-time `/api/auth/refresh` deserialization uses `ClientJsonSerializerOptions.Default` — the API's camelCase `RefreshResponse` payload binds identically (verified `AddJsonOptions` in the API's `Program.cs` is camelCase for properties and dictionary keys).
- [x] Contract tests pin both migrated sites: `ProblemDetailsClientContractTests`, `AuthRefreshResponseClientContractTests` (alongside the existing `PaymentPreferenceResponseClientContractTests`, which stay green).
- [x] `dotnet build` (root `ArggonStores.slnx`) — 0 errors.
- [x] `dotnet test tests/ArggonStores.Web.Tests` — all green.

## Notes

- Shared instance left unchanged (no new config surface): no per-site difference was
  justified — both sites deserialize the same camelCase API payloads the shared
  instance already targets.
- Out of scope (reported to coordinator): `PosCartState.cs` and `OrderTokenStorage.cs`
  still build ad-hoc options, but they round-trip app-persisted localStorage JSON, not
  API wire payloads — different semantics, candidates for a separate item.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #212: analisis por sitio solido - ambos deserializan payloads camelCase del mismo API, el flag CaseInsensitive del sitio 1 era tolerancia inalcanzable (el gate previo ya exige keys lowercase) y el sitio 2 bindea identico con policy camelCase; instancias compartidas sin nueva superficie de config; contract tests nuevos pinnnean ambos sitios contra la instancia real (patron #151). Tradeoff documentado: case-sensitivo contra names convertidos - consistente con el resto de consumers. 1302/1302. Los options de localStorage (PosCartState/OrderTokenStorage) quedan separados con justificacion (dominio distinto).
