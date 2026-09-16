---
type: task
status: in_progress
id: task-issue-47
title: "issue #47: API: limitar número de líneas por request en CartService.UpsertCartAsync"
assignee: Arggon
branch: feat/task-issue-47
parent: story-imported-issues
labels: [enhancement]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T23:41:18.562Z"
issue: 47
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-47
---
### Problema
`CartService.UpsertCartAsync` (src/api/ArggonStores.Application/Cart/CartService.cs ~línea 74) solo valida `Count == 0`. Un payload con miles de líneas (cada una con lookup en `GetProductAvailabilityAsync`) permite amplificar trabajo por request.

### Contexto
Descubierto en code review de seguridad del PR #360 (issue #285): al relajar la granularidad de peso a 2 decimales los carritos pueden tener más líneas fraccionadas, lo que agrava la amplificación.

### Sugerencia
Validar un máximo razonable de líneas (p. ej. 100–200) con `Error.Validation`, consistente con el estilo de las demás validaciones del servicio.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #47

### Acceptance
- [x] `CartService.UpsertCartAsync` rejects requests with more than `MaxLinesPerUpsert` (100) lines via `Error.Validation` with structured code `too-many-lines` and `maxLines` metadata, checked before any repository access.
- [x] Constant lives in `src/api/ArggonStores.Application/Cart/CartService.cs` (`CartService.MaxLinesPerUpsert`); error code/metadata keys in `src/shared/ArggonStores.Shared/Cart/CartErrorCodes.cs` / `CartSyncErrorMetadata.cs`.
- [x] Coded error flows through `ErrorHttpMapper` as 400 ProblemDetails (same path as insufficient-stock).
- [x] Storefront client (`StorefrontCartState.RecordLineErrorFromSyncFailure`) maps the code to a dedicated Spanish message instead of the generic sync-failed one.
- [x] Unit tests: boundary (100 lines accepted) and cap+1 rejected with code/metadata + no DB lookups. Integration test: 101-line POST → 400 with `code`/`maxLines` extensions.
- [x] `dotnet build` clean; full `tests/ArggonStores.Api.Tests` suite green (1010 passed).

### 2026-09-16 @Arggon
Review verdict (coordinator): APPROVED. PR #126: cap de 100 líneas (const pública MaxLinesPerUpsert) verificado contra el request crudo ANTES de cualquier lookup; error tipado CartErrorCodes.TooManyLines + metadata maxLines vía ErrorHttpMapper (mismo camino que insufficient-stock); cliente mapea a mensaje dedicado sin acción de ajuste. Boundary tests unit + integración (101 líneas → 400 con extensiones top-level RFC 9457). 1010/1010.
