---
type: task
status: in_progress
id: task-issue-431
title: "issue #431: Tests: pin de edge cases restantes de ReadPageFromUri (page duplicado y clave codificada)"
assignee: Arggon
branch: feat/task-issue-431
parent: story-imported-issues
labels: [tests, storefront]
created: "2026-09-18"
updated: "2026-09-18"
claimed_at: "2026-09-18T17:22:11.274Z"
issue: 431
worktree_path: /home/arggon/Projects/ArggonStores-task-issue-431
---

# issue #431: Tests: pin de edge cases restantes de ReadPageFromUri (page duplicado y clave codificada)

### Problema
Follow-up del security review de #311 (PR #429). El cubrimiento de `ReadPageFromUri` deja dos ramas de parseo sin pin — hoy deterministas y sin riesgo de inyección (la salida siempre es `int >= 1`), pero sin test que documente el contrato:

1. **`page` duplicado**: `?page=2&page=999` — el parseo hace first-match-wins (`foreach` + `return` en el primer par, `Storefront.razor.cs` `ReadPageFromUri`). Un `[InlineData]` más en la teoría `DeepLink_InvalidPageValues_LoadFirstPage` (o un fact dedicado) fijaría que carga página 2, no 999.
2. **Clave codificada**: `%70age=2` no se reconoce como `page` (comparación cruda de la clave) — asimetría con el lado de escritura, que usa `HttpUtility.ParseQueryString` con re-encoding. Un test fijaría que la clave codificada carga página 1 y que el round-trip de escritura no inventa un segundo `page`.

### Tareas
- [x] `[InlineData("?page=2&page=999")]` → requested page 2 (en `StorefrontPaginationTest`).
  - Nota: implementado como fact dedicado `DeepLink_DuplicatePageKey_FirstMatchWins` en `StorefrontUrlSyncTest` (donde vive todo el parseo de deep-links; el caso no es un "valor inválido" y no encajaba en la teoría que espera página 1).
- [x] Navegar a `/%70age=2` → página 1, y tras un cambio de página la URL resultante no duplica la clave.
  - Desvío documentado: `System.Uri` canonicaliza `%70` → `p` (escape no reservado) al construir `new Uri(NavigationManager.Uri).Query`, tanto en el harness bUnit como en producción — la comparación cruda de clave es inobservable en esta capa y `%70age=2` se parsea exactamente como `page=2` (una mutación que decodifica la clave es un no-op, verificado). El test pinnea el comportamiento real: carga canónica página 2 + round-trip de escritura que deja una sola clave `page` (nunca duplica).

### Contexto
- Dos casos adicionales (uno o dos tests, < 20 líneas) en `StorefrontPaginationTest`.
- Ambos casos deberían fallar si alguien "arregla" el parseo (decodificando la clave o cambiando first-wins por last-wins) sin querer.

### Acceptance
- [x] `dotnet test tests/ArggonStores.Web.Tests` verde con los dos casos nuevos cubriendo page duplicado y clave codificada. (1360/1360; verificación por mutación: last-wins rompe el fact de page duplicado, escritor que agrega rompe el fact de clave codificada, lector que decodifica es no-op.)

---
_Importado manualmente desde Arggon/ArggonStores#431 (creado post-importación del 2026-09-16)._
> imported from issue #431

### 2026-09-18 @Arggon
Tests landed on feat/task-issue-431 (commit 8d320322): two facts in StorefrontUrlSyncTest — DeepLink_DuplicatePageKey_FirstMatchWins (?page=2&page=999 -> page 2, never 999) and DeepLink_EncodedPageKey_BehavesLikePageParam_WriterLeavesSinglePageKey. DEVIATION on the encoded-key case: System.Uri canonicalizes %70 (unreserved escape) when building new Uri(NavigationManager.Uri).Query, in bUnit AND production, so the raw-key comparison is unobservable at this layer and %70age=2 parses exactly like page=2; a decode-reader mutation is a no-op (verified). The fact pins the canonicalized load plus the SyncPageToUrl round-trip leaving a single page key (never duplicated). Mutation checks: last-wins breaks the duplicate-page fact; an appending writer breaks the encoded-key fact; a decoding reader changes nothing. Full Web.Tests suite 1360/1360 green. PR to dev next.

### 2026-09-18 @Arggon
Review verdict (coordinator): APPROVED. PR #441 — desvío correcto y bien documentado: la premisa del issue sobre %70age era inobservable (System.Uri canonicaliza escapes no-reservados antes del parser); tests pinean el contrato real (first-match-wins + round-trip single page key) con criterio de mutación verificado (first→last falla, Add-duplicante falla, decodificador no-op). Placement en StorefrontUrlSyncTest justificado. Suite 1360/1360. Mergeado en dev. Issue GH #431 cerrado con la corrección de premisa.
