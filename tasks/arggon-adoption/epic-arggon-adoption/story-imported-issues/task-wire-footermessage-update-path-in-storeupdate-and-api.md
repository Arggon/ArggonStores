---
type: task
status: in_progress
id: task-wire-footermessage-update-path-in-storeupdate-and-api
title: Wire FooterMessage update path in Store.Update and API
assignee: Arggon
branch: feat/task-wire-footermessage-update-path-in-storeupdate-and-api
parent: story-imported-issues
labels: [api, blazor]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T02:00:48.335Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-wire-footermessage-update-path-in-storeupdate-and-api
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-wire-footermessage-update-path-in-storeupdate-and-api.md
  Leaves live only under a story. id is the filename stem: task-wire-footermessage-update-path-in-storeupdate-and-api.
  CLI `arggon create task wire-footermessage-update-path-in-storeupdate-and-api` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Wire FooterMessage update path in Store.Update and API

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] `Store.Update(...)` acepta FooterMessage (parámetro opcional `footerMessage`), lo asigna cuando no es null y valida el máximo de 500 caracteres (DomainValidationException), consistente con `HasMaxLength(500)` en PosDbContext.
- [x] `UpdateStoreDto.FooterMessage` (ya existía en src/shared/ArggonStores.Shared) se propaga en `StoreService.UpdateAsync` → `store.Update(...)`.
- [x] Tests de dominio (StoreBehaviorTests): set, unchanged cuando es null, throw si >500.
- [x] Tests unitarios de servicio (StoreServiceUnitTests): DTO mapea FooterMessage; sin FooterMessage se conserva el existente; >500 lanza.
- [x] Tests de integración (StoreServiceTests, Testcontainers PostgreSQL): persistencia en DB, conservación al omitir, límite de 500.
- [x] `dotnet build` (root slnx) sin errores; suites Store-related 52/52 en verde.
- [x] Nota UI: la página admin no tiene formulario de edición de Store (StoreCrudService.UpdateStoreAsync no tiene callers); fuera del alcance de este ítem — follow-up sugerido.

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #135 (task-issue-71). Store.Update(...) y UpdateStoreDto no manejan FooterMessage: UpdateAsync acepta request.FooterMessage pero lo ignora silenciosamente, y no existe camino de dominio para setearlo post-construcción (solo writes directos/seed). Es decir: el footer message no es configurable vía API hoy. Wire: incluir en Update, propagar en DTO/service, test.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #144: Store.Update con parámetro opcional (null = sin cambio, semántica patch), validación 500 chars consistente con HasMaxLength, propagación en UpdateAsync; 8 tests (dominio/servicio/integración con persistencia real). Hallazgo archivado: no existe formulario admin de edición del Store (StoreCrudService.UpdateStoreAsync sin callers) — follow-up para cerrar el loop end-to-end.
