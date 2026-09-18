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
- Usar `shadow-hero` en el hero del storefront o ajustar spec/escala.
- Añadir un token de sombra para fondos oscuros (o una capa extra) para restaurar la profundidad de la card de Login.

### Verificación
- Smoke visual Playwright de /login y / (storefront).

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #72
