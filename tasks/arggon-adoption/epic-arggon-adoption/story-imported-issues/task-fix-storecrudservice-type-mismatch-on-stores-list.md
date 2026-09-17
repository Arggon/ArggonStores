---
type: task
status: in_progress
id: task-fix-storecrudservice-type-mismatch-on-stores-list
title: Fix StoreCrudService type mismatch on stores list
assignee: Arggon
branch: feat/task-fix-storecrudservice-type-mismatch-on-stores-list
parent: story-imported-issues
labels: [blazor, refactor]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T21:16:57.394Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-fix-storecrudservice-type-mismatch-on-stores-list
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-fix-storecrudservice-type-mismatch-on-stores-list.md
  Leaves live only under a story. id is the filename stem: task-fix-storecrudservice-type-mismatch-on-stores-list.
  CLI `arggon create task fix-storecrudservice-type-mismatch-on-stores-list` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Fix StoreCrudService type mismatch on stores list

## Context

Origin: review of PR #135 (task-issue-71). `GET /api/stores` (`StoresController.GetAll`) returns `List<StoreSummaryDto>`, but the Blazor client (`IStoreCrudService`/`StoreCrudService.GetStoresAsync`) declared and deserialized `List<StoreDto>`. It worked only through JSON shape tolerance (extra `StoreDto` fields silently null), which is a type mismatch against the API contract. Resolution per item body: use the correct DTO (`StoreSummaryDto`) — no dedicated endpoint needed, the API already projects summaries. PR #156's admin StoreDetails page uses `GetStoreAsync` (full `StoreDto` via `/api/stores/{id}`), which was already correctly typed and is untouched.

## Acceptance

- [x] `IStoreCrudService.GetStoresAsync` and `StoreCrudService.GetStoresAsync` are typed `QueryResult<List<StoreSummaryDto>>`, matching the `List<StoreSummaryDto>` payload of `GET /api/stores`.
- [x] Client tests pin the summary contract: endpoint URL + typed summary data, list caching under the `stores` key, and cache invalidation on update (`tests/ArggonStores.Web.Tests/Services/StoreCrudServiceTests.cs`).
- [x] `dotnet build` (root `ArggonStores.slnx`) green; `tests/ArggonStores.Web.Tests` fully green (1302/1302, including the 3 new tests).

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #135 (task-issue-71). El admin stores list bindea /api/stores (que devuelve List<StoreSummaryDto>) a List<StoreDto> en StoreCrudService — funciona por tolerancia de forma JSON pero es un type mismatch. Alinear tipos (endpoint dedicado de summary o usar el DTO correcto) + test.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #210: mismatch mapeado en dev actual - GetStoresAsync declaraba List<StoreDto> para un endpoint que devuelve List<StoreSummaryDto> (funcionaba por tolerancia de forma JSON, con Phone/Email/Hours/etc. silenciosamente null); retipado a StoreSummaryDto en interface e implementacion; 3 tests nuevos (forma + cache + invalidacion). Hallazgo: el mismatch era LATENTE (cero consumers de pagina en dev tras el split ISP). Follow-up archivado: auditar el typing de los consumers de /api/public/stores.
