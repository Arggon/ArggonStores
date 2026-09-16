---
type: task
status: todo
id: task-issue-71
title: "issue #71: Admin: StoreSummaryDto.FooterMessage never populated in summary projections"
parent: story-imported-issues
labels: []
created: "2026-09-16"
updated: "2026-09-16"
issue: 71
---
Found during #275 (code review, minor).

`StoreSummaryDto.FooterMessage` exists on the DTO but `StoreService.GetAllAsync`/`GetActiveStoresAsync` summary projections never populate it (`src/api/ArggonStores.Application/Stores/StoreService.cs:33-72`).

Options: map `FooterMessage = s.FooterMessage` in the projections, or remove the unused DTO property.

Labels suggested: enhancement, priority-low

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #71
