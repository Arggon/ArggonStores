---
type: task
status: in_progress
id: task-issue-74
title: "issue #74: Refactorizar reglas de emoji a tabla de datos y matching por límite de palabra"
assignee: Arggon
branch: feat/task-issue-74
parent: story-imported-issues
labels: [blazor, refactor]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T12:50:07.075Z"
issue: 74
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-74
---
### Problema
Tras consolidar el mapeo producto→emoji en `Services/ProductEmoji.cs` (issue #273, PR #321), el catálogo quedó como cadena de ~47 `if` imperativos:

- Agregar una regla requiere editar control de flujo; con sinonimos/variantes sin acento las keywords se duplican a mano (`"brócoli"/"brocoli"`).
- Matching por substring sin límite de palabra es frágil: `Contains("pan")` matchea "panela"/"pantano"; `Contains("te ")` es accidentalmente frágil.
- Las categorías no se hacen `Trim()` (`" Limpieza "` no matchea el switch).

### Solución propuesta
- Convertir las reglas a una tabla de datos ordenada (`private static readonly (string[] Keywords, string Emoji)[]`) + `Dictionary<string,string>` para categorías (`StringComparer.OrdinalIgnoreCase`); `GetEmoji` queda en ~10 líneas y habilita tests `[Theory]`/`[MemberData]` sobre la tabla.
- Word-boundary matching simple para keywords cortas/ambiguas.
- `category?.Trim().ToLowerInvariant()`.

### Verificación
- `dotnet test tests/ArggonStores.Web.Tests --filter ProductEmoji`
- Tests parametrizados cubriendo sinonimos, variantes sin acento y límites de palabra.

### Acceptance

- [x] Rules converted to an ordered data table (`(string[] Keywords, string[] CategoryKeywords, string Emoji)[]`) plus a `Dictionary<string,string>` category fallback with `StringComparer.OrdinalIgnoreCase`; `GetEmoji` is a ~10-line loop with first-match-wins ordering.
- [x] Name and category keywords match at word boundaries (ordinal, invariant-lowered; trailing plural "s" tolerated so plural names like "Manzanas"/"Bananas" keep matching); `category?.Trim()` applied before the exact category fallback.
- [x] Parametrized tests (`[Theory]` + `[MemberData]` over the table) cover synonyms, accentless variants and word boundaries, including substrings that must no longer match ("panceta", "papaya", "reserva", "ajonjolí") and representative seeded-catalog names.
- [x] Spec `spec-product-emoji-mapping-083` synopsis updated to the word-boundary contract (docs travel with code); `arggon spec validate` clean.
- [x] `dotnet build` at root and `dotnet test tests/ArggonStores.Web.Tests` green.

Origen: code review de PR #321 (Major #1/#2 y minors #3-#5). Se pospuso deliberadamente: la cadena ordenada fue decisión de diseño documentada en el change 2026-09-07-consolidate-product-emoji.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #74

### 2026-09-16 @Arggon
Evidencia concreta de la ola W06 del refactor de specs (PR #94, task-refactor-specs-w06-storefront-pages): `ProductEmoji.cs` confirma matching por `name.Contains(...)` — p. ej. "Panceta" matchea la regla "pan" (🥖) y "té" se aproxima con un hack de string `"te "`. La spec `spec-product-emoji-mapping-083` fue reescrita al contrato (Propósito real, degradación null-category verificada) y documenta el matching actual; este item sigue siendo el place para migrar a tabla de datos + límite de palabra.

### handoff 2026-09-17 @Arggon — next: Coordinator code-review of draft PR #179 (base dev), then merge; word-boundary semantics change documented on the PR body
- branch: feat/task-issue-74

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #179: tabla de 46 reglas ordenada por especificidad + CategoryEmoji con claves sin acentos; word-boundary con tolerancia de plural s - decision de diseno justificada (evita regresar Bananas/Croissants del catalogo sembrado); substrings fragiles que dejaron de matchear documentados (pan/Panela, papa/Papaya, res/Reserva, ajo/Ajonjoli...). Tabla entera pinneda por theories MemberData; spec 083 actualizada in-PR. 1181/1181.
