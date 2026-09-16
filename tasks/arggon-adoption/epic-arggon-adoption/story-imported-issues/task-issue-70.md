---
type: task
status: todo
id: task-issue-70
title: "issue #70: Refactor: centralize Store→PublicStoreDto mapping (currently duplicated in PublicController)"
parent: story-imported-issues
labels: []
created: "2026-09-16"
updated: "2026-09-16"
issue: 70
---
Found during #275 (code review, nit).

Manual entity→DTO mapping in `PublicController.GetBySubdomain` (`src/api/ArggonStores.Api/Controllers/PublicController.cs:28-44`) overlaps `StoreService.MapToDto` and creates a second place to remember new fields — exactly the class of bug fixed in #275 (`FooterMessage` was mapped in neither). Introduce a shared mapper or have the Application layer return the public DTO directly.

Labels suggested: refactor, tech-debt

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #70
