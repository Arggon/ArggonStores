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
- [ ] `[InlineData("?page=2&page=999")]` → requested page 2 (en `StorefrontPaginationTest`).
- [ ] Navegar a `/%70age=2` → página 1, y tras un cambio de página la URL resultante no duplica la clave.

### Contexto
- Dos casos adicionales (uno o dos tests, < 20 líneas) en `StorefrontPaginationTest`.
- Ambos casos deberían fallar si alguien "arregla" el parseo (decodificando la clave o cambiando first-wins por last-wins) sin querer.

### Acceptance
- [ ] `dotnet test tests/ArggonStores.Web.Tests` verde con los dos casos nuevos cubriendo page duplicado y clave codificada.

---
_Importado manualmente desde Arggon/ArggonStores#431 (creado post-importación del 2026-09-16)._
> imported from issue #431
