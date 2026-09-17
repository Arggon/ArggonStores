---
type: task
status: in_progress
id: task-issue-71
title: "issue #71: Admin: StoreSummaryDto.FooterMessage never populated in summary projections"
assignee: Arggon
branch: feat/task-issue-71
parent: story-imported-issues
labels: []
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T00:19:05.236Z"
issue: 71
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-71
---
Found during #275 (code review, minor).

`StoreSummaryDto.FooterMessage` exists on the DTO but `StoreService.GetAllAsync`/`GetActiveStoresAsync` summary projections never populate it (`src/api/ArggonStores.Application/Stores/StoreService.cs:33-72`).

Options: map `FooterMessage = s.FooterMessage` in the projections, or remove the unused DTO property.

Labels suggested: enhancement, priority-low

### Acceptance (task-issue-71)

- [x] Resolution chosen: **populate** — `FooterMessage = s.FooterMessage` added to both summary projections (`GetAllAsync`, `GetActiveStoresAsync`) in `src/api/ArggonStores.Application/Stores/StoreService.cs`. Not removed because `PublicController` serves `StoreSummaryDto` publicly and keeping parity with detail mapping is lower risk than removing a shared DTO field.
- [x] Tests added: `GetAll_PopulatesFooterMessage` and `GetActiveStores_PopulatesFooterMessage` in `tests/ArggonStores.Api.Tests/Services/StoreServiceUnitTests.cs`.
- [x] `dotnet build` at root: 0 errors.
- [x] `dotnet test tests/ArggonStores.Api.Tests`: 1016/1016 passed.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #71

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #135: resuelto por POPULATE (paridad con detail mapping, menor riesgo que remover campo del DTO compartido) en ambas proyecciones (GetAll/GetActiveStores); 2 tests con reflection sobre private setter. Hallazgo mayor archivado como follow-up: Store.Update ignora FooterMessage — no existe camino de API para configurarlo (gap funcional separado); también anotado el type mismatch List<StoreSummaryDto>→List<StoreDto> en StoreCrudService.
