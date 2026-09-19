---
type: task
status: in_progress
id: task-issue-72
title: "issue #72: Token shadow-hero definido pero sin uso; Login perdió la capa de sombra oscura en fondo oscuro"
assignee: Arggon
branch: feat/task-issue-72
parent: story-imported-issues
labels: [blazor, priority-low, refactor]
created: "2026-09-16"
updated: "2026-09-18"
claimed_at: "2026-09-18T23:12:11.776Z"
issue: 72
worktree_path: /home/arggon/Projects/ArggonStores-task-issue-72
---
### Problema
Dos hallazgos del code review de #274:

1. `--shadow-hero` (`Styles/app.css`) tiene 0 usos en .razor. El spec lo exige en la escala, pero conviene usarlo realmente (p. ej. en el hero del Storefront) o documentar por qué queda reservado.
2. `Login.razor` (~línea 21): la card tenía una sombra de dos capas `0 8px 32px rgba(26,111,255,0.08), 0 2px 8px rgba(0,0,0,0.2)` y quedó mapeada a `shadow-md` de una sola capa; sobre el fondo oscuro del login se pierde profundidad.

### Propuesta
- [x] Usar `shadow-hero` en el hero del storefront o ajustar spec/escala. → Documentado como **reservado** en DESIGN.md: su único uso (`Storefront.razor:18`) se perdió en el rewrite `d06b919e`; el archivo está fuera de alcance de este task (edición paralela). Re-aplicar al restylear esa superficie.
- [x] Añadir un token de sombra para fondos oscuros (o una capa extra) para restaurar la profundidad de la card de Login. → Nuevo token `--shadow-dark` (dos capas: `0 8px 32px` tinte primario 8% + `0 2px 8px` oclusión oscura 20%, geometría original pre-#323), aplicado como `shadow-dark` en `Login.razor:21`; escala documentada en DESIGN.md.

### Verificación
- Smoke visual Playwright de /login y / (storefront). → Lo corre el coordinator al revisar la PR (profundidad de la card de login sobre el fondo `chrome-dark`; hero del storefront sin regresiones). Suite Web.Tests: 1384/1384 verde.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #72

### 2026-09-18 @Arggon
Implementado en feat/task-issue-72 (PR a dev).

1) Login depth: nuevo token @theme --shadow-dark = 0 8px 32px color-mix(primary 8%) + 0 2px 8px rgba(0,0,0,0.2) — geometría exacta de la sombra de dos capas original (0_8px_32px_rgba(26,111,255,0.08),0_2px_8px_rgba(0,0,0,0.2)) que 570e5051 (#323, migración a tokens) colapsó en shadow-md de una capa. Login.razor:21 ahora usa shadow-dark. Nomenclatura sigue el patrón dark existente (chrome-dark, glass-search-dark).

2) shadow-hero: huérfano por accidente, no a propósito — 3858c6b8 lo usaba en Storefront.razor:18 y el rewrite d06b919e eliminó ese div sin reemplazo. Storefront.razor* está fuera de alcance de este task (edición paralela), así que quedó DOCUMENTADO COMO RESERVADO en DESIGN.md (re-aplicar al restylear el hero del storefront, no sustituir por shadow-xl/modal).

3) DESIGN.md: documentado shadow-dark + regla dark-surface, agregado shadow-card-soft (existía en app.css sin documentar), eliminado snippet muerto --shadow-tint (removido en 570e5051).

4) CSS regenerado: .shadow-dark emitido + 9 utilidades que estaban stale en el CSS versionado (gap-12, mt-12, md:py-8, etc. — todas verificadas en uso real en razor); 0 reglas eliminadas (verificado por set-diff de reglas).

5) Suite: dotnet build 0 errores; Web.Tests 1384/1384 verde.

Smoke Playwright para el review: /login — card glass sobre fondo chrome-dark debe recuperar profundidad (sombra visible bajo la card, no plancha); / (storefront) — sin regresiones (no se tocó; shadow-hero sigue reservado).

### 2026-09-19 @Arggon
Review verdict (coordinator): APPROVED con smoke real. PR #451 — arqueología exacta (570e5051 colapsó la doble capa del login; d06b919e dejó shadow-hero huérfano); shadow-dark con la geometría original (tinte + oclusión 0 2px 8px rgba(0,0,0,.2)); DESIGN.md con regla dark-surface + token reservado documentado + limpieza de snippet muerto; CSS regenerado con diff mínimo (9 utilidades stale catch-up, 0 eliminadas). SMOKE: /login renderiza shadow-dark computado de dos capas. Suite 1384/1384. Mergeado en dev. Issue GH #325 cerrado.
