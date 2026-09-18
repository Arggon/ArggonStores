---
type: task
status: in_progress
id: task-issue-61
title: "issue #61: CSS muerto: utilidad .font-label referenciada 16+ veces pero sin regla en app.css"
assignee: Arggon
branch: feat/task-issue-61
parent: story-imported-issues
labels: [enhancement, blazor, priority-low]
created: "2026-09-16"
updated: "2026-09-18"
claimed_at: "2026-09-18T03:48:42.098Z"
issue: 61
worktree_path: /home/arggon/Projects/ArggonStores-task-issue-61
---
### Problema
La clase `font-label` se usa en `Storefront.razor`, `CheckoutPanel.razor`, `PosAddItemModalLayout.razor`, etc. (16+ usos), pero Tailwind v4 no tiene esa utilidad y `app.css` solo define `.font-headline` manualmente — `font-label` no genera ninguna regla (verificado en PR #336). Pariente de #325 (token shadow-hero muerto).

### Solución propuesta
Definir `--font-label` + utilidad `font-label` en el `@theme` de Tailwind (ver DESIGN.md) o reemplazar los usos por la utilidad correcta.

### Verificación
`npm run build:css` genera la regla y el render visual no cambia (o cambia al tipografía intended de DESIGN.md).

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #61
