---
type: task
status: in_progress
id: task-issue-34
title: "issue #34: Web: retirar fallback legacy por substring \\\\\\\\\\\\\\\"Insufficient stock\\\\\\\\\\\\\\\" en clasificación de rechazos de carrito"
assignee: Arggon
branch: feat/task-issue-34
parent: story-imported-issues
labels: [enhancement]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T23:59:57.402Z"
issue: 34
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-34
---
## Contexto
Follow-up de #291 (PR #381): la clasificación de rechazos de sync del carrito ahora usa el código estructurado `insufficient-stock` de ProblemDetails. El matching por substring del mensaje (`StorefrontCartState.RecordLineErrorFromSyncFailure`, bloque `legacyInsufficientStock`) y sus tests de formato bare-string se conservaron solo como compatibilidad transicional.

## Propuesta
Una vez desplegado el contrato ProblemDetails en todos los clientes:
- Eliminar el fallback por texto en `StorefrontCartState.cs` (`errorText` + `legacyInsufficientStock`).
- Eliminar los tests que ejercitan bodies bare-string de la era pre-ProblemDetails.

## Referencia
- Dead-code review de la rama `arggon/issue-291-structured-cart-errors` (literal duplicado CartService writer + StorefrontCartState reader; tercer uso preexistente no relacionado en `WebhookEventProcessor.cs:179`).

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #34

## Acceptance

- [x] Server contract verified: `CartService.UpsertCartAsync` emits `CartErrorCodes.InsufficientStock` (+ metadata) on every insufficient-stock rejection; `ErrorHttpMapper.ToActionResult` maps coded validation errors to ProblemDetails extensions. No uncoded stock-rejection path exists.
- [x] Substring fallback removed from `StorefrontCartState.RecordLineErrorFromSyncFailure` (`errorText` / `legacyInsufficientStock` / local-stock inference gone); classification is code-only, uncoded errors fall to the generic `cart-sync-failed` path.
- [x] Cart-flow sweep: no other message-substring classification remains in the cart sync path (remaining `Contains(` hits in Web are unrelated: ProductEmoji, OAuth query, endpoint matching).
- [x] Tests updated: bare-string-era tests removed/replaced; new test proves uncoded "Insufficient stock" text classifies as generic; coded-without-quantity no longer infers local stock. `dotnet build` clean; `tests/ArggonStores.Web.Tests` 919/919 green.
