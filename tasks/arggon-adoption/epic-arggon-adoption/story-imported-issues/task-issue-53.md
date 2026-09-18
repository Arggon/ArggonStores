---
type: task
status: in_progress
id: task-issue-53
title: "issue #53: Storefront: agregar páginas legales/de soporte (Privacidad, Términos, Centro de ayuda, Contacto) y re-enlazar footer"
assignee: Arggon
branch: feat/task-issue-53
parent: story-imported-issues
labels: [enhancement, blazor]
created: "2026-09-16"
updated: "2026-09-18"
claimed_at: "2026-09-18T21:46:26.742Z"
issue: 53
worktree_path: /home/arggon/Projects/ArggonStores-task-issue-53
---
### Contexto
En #280 se eliminaron los 6 dead links (`href="#"`) del footer de `PublicLayout.razor` en vez de crear páginas stub: "Centro de ayuda", "Contacto", "Privacidad" (x2), "Términos" (x2). Las secciones "Soporte" y "Legal" del footer quedaron removidas a la espera de contenido real.

### Propuesta
Cuando exista contenido real, crear las páginas (Blazor `@page`) y re-introducir las secciones "Soporte" y "Legal" del footer apuntando a rutas reales:
- `/privacy`, `/terms` (legal)
- `/help`, `/contact` (soporte)

Notas del change archivado `2026-09-10-fix-public-layout-footer-dead-links`:
- Re-incorporar ambas columnas en un solo change (evita reintroducir anchors muertos).
- El grid del footer quedó en 2 columnas; al re-agregar secciones volver a 3-4 columnas.
- Spec aplicable: `openspec/specs/ui/layout-system.md` (Global Footer Component — "relevant links").

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #53
