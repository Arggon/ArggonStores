---
type: task
status: in_progress
id: task-issue-70
title: "issue #70: Refactor: centralize Store→PublicStoreDto mapping (currently duplicated in PublicController)"
assignee: Arggon
branch: feat/task-issue-70
parent: story-imported-issues
labels: []
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T02:53:31.604Z"
issue: 70
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-70
---
Found during #275 (code review, nit).

Manual entity→DTO mapping in `PublicController.GetBySubdomain` (`src/api/ArggonStores.Api/Controllers/PublicController.cs:28-44`) overlaps `StoreService.MapToDto` and creates a second place to remember new fields — exactly the class of bug fixed in #275 (`FooterMessage` was mapped in neither). Introduce a shared mapper or have the Application layer return the public DTO directly.

Labels suggested: refactor, tech-debt

## Acceptance

- [x] Single canonical `Store → PublicStoreDto` mapper: `PublicStoreMapper.ToPublicStoreDto` in `src/api/ArggonStores.Application/Stores/PublicStoreMapper.cs` (next to `StoreService.MapToDto`).
- [x] `PublicController.GetBySubdomain` uses the canonical mapper; inline mapping removed.
- [x] Audited other sites: `StoreSummaryDto` projections in `StoreService` are a different DTO (summary shape), not duplicates; no other `PublicStoreDto` mapping exists.
- [x] Trim normalization (task-issue-75) preserved in the mapper; DTO shape and endpoint behavior unchanged.
- [x] `dotnet build` at root: 0 errors. `tests/ArggonStores.Api.Tests`: 1049/1049 passed, tests UNCHANGED.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #70

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #155: el inventario encontró UN solo sitio de mapping (la premisa de duplicación estaba desactualizada — probablemente ya deduplicada), pero la centralización igual aporta: PublicStoreMapper.ToPublicStoreDto en Application junto a MapToDto, preservando el trim de #149; 1049/1049 con tests SIN cambios (paridad). Resolver también consolidó el trabajo parcial de la sesión interrumpida.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #155: el inventario encontro UN solo sitio de mapping (la premisa de duplicacion estaba desactualizada), pero la centralizacion aporta: PublicStoreMapper.ToPublicStoreDto en Application junto a MapToDto, preservando el trim de #149; 1049/1049 con tests SIN cambios (paridad). Tambien consolido el trabajo parcial de la sesion interrumpida.
