---
type: task
status: in_progress
id: task-api-endurecer-register-con-errores-tipados
title: "API: endurecer Register con errores tipados"
assignee: Arggon
branch: feat/task-api-endurecer-register-con-errores-tipados
parent: story-imported-issues
labels: []
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T20:30:52.575Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-api-endurecer-register-con-errores-tipados
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-api-endurecer-register-con-errores-tipados.md
  Leaves live only under a story. id is the filename stem: task-api-endurecer-register-con-errores-tipados.
  CLI `arggon create task api-endurecer-register-con-errores-tipados` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# API: endurecer Register con errores tipados

## Context

The anonymous `POST /api/stores/register` endpoint used to catch `DomainValidationException` and echo `ex.Message`. It was safe only because every message thrown by `StoreService.RegisterAsync` happened to be client-curated; any future throw with internal detail would leak to anonymous clients. The repo's established conventions (ErrorOr `Error.Validation` with codes + `ErrorHttpMapper`) remove the echo path entirely.

## Acceptance

- [x] `StoreService.RegisterAsync` returns `ErrorOr<RegisterStoreResponseDto>`: every known failure is a coded `Error.Validation` ("Store.*") with the same curated client-safe copy; the service no longer throws on the register path. Duplicate subdomain/username deliberately stay `Error.Validation` (400) — pinned by spec rate-limiting-087 and the CI deploy idempotency check (400 + "already exists").
- [x] `StoresController.Register` has no catch: `result.IsError` → log Warning + `ToActionResult(result.FirstError)`; unexpected exceptions fall through to the global exception handler's generic 500 (no exception message/type reaches the client).
- [x] Regression tests (`tests/ArggonStores.Api.Tests/Controllers/StoresRegisterErrorSanitizationTests.cs`): a stub `IStoreService` throwing an internal-looking `DomainValidationException` yields the generic 500 with no internal detail; duplicate subdomain and invalid subdomain keep their exact curated 400 copy. `StoreServiceUnitTests` Register_* tests updated to assert error type/code/curated description.
- [x] `dotnet build` green; full `dotnet test tests/ArggonStores.Api.Tests` green.
- [x] `docs/specs/spec-controller-error-handling-038.md` documents the contract ("Anonymous store registration surfaces only curated typed errors"); `arggon spec validate` clean.

## Notes

### 2026-09-16 @Arggon
Origen: code review de task-issue-40 (PR #86). `StoresController.Register` (anónimo) hoy devuelve `ex.Message` de `DomainValidationException` y es seguro solo porque todos los mensajes actuales de `StoreService` son curados para cliente; un throw futuro con detalle interno filtraría a clientes anónimos. Propuesta: errores tipados vía Result (o lista blanca de mensajes) + test de regresión que assertee ausencia de detalle interno.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #208: RegisterAsync ahora ErrorOr con errores codificados Store.* y copy curada intacta; sin catch - excepciones inesperadas caen al handler global (500 saneado con traceId, imposible que un mensaje interno llegue al anonimo); test de regresion de leak con DomainValidationException plantada -> 500 generico sin detalle; duplicado de subdominio queda 400 VALIDACION por contrato de CI (provisioning idempotente grep 'already exists') - documento en comentarios. 1056/1056. Follow-up archivado: otros echo de ex.Message en StoresController (tras Authorize, menor) -> migrar controlador completo a Result.
