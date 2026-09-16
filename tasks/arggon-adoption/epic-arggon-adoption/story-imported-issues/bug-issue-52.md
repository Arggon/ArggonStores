---
type: bug
status: in_progress
id: bug-issue-52
title: "issue #52: UI: contraste insuficiente de text-white/30 sobre fondo oscuro (footer/login, WCAG)"
assignee: Arggon
branch: fix/bug-issue-52
parent: story-imported-issues
labels: [bug, blazor, ux]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T22:46:49.281Z"
issue: 52
worktree_path: /home/arggon/Projects/ArggonStores-am-bug-issue-52
---
### Problema
Varios textos secundarios usan `text-white/30` sobre fondos oscuros (`PublicLayout.razor` copyright, `Login.razor` copyright, etc.). Con ~30% de opacidad sobre `chrome-dark`, el ratio de contraste probablemente falla WCAG 2.1 AA (4.5:1 para texto normal).

Detectado en code review de #280 (preexistente, no introducido por ese PR).

### Propuesta
- Auditar usos de `text-white/30` (y `/40` en textos informativos) en el design system "Cart Arc".
- Subir a un token con contraste AA (p. ej. `text-white/50+` o un token dedicado `text-muted`).
- Actualizar `DESIGN.md` con el token elegido.

### Verificación
- Contraste ≥ 4.5:1 medido en los fondos donde se usa.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #52
