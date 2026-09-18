---
type: task
status: in_progress
id: task-issue-80
title: "issue #80: Storefront: evaluar drawer/paso fullscreen para checkout en mobile"
assignee: Arggon
parent: story-imported-issues
labels: [enhancement, blazor, ux]
created: "2026-09-16"
updated: "2026-09-18"
claimed_at: "2026-09-18T03:30:58.498Z"
issue: 80
---
### Contexto
Follow-up de #269 (implementado en PR #312): el checkout inline ahora hace scroll + foco al revelarse y cumple WCAG 2.2 AA (SC 2.4.11). El drawer/paso fullscreen en mobile quedó **diferido** deliberadamente en el diseño del change `fix-storefront-checkout-scroll-focus`.

### Propuesta
Evaluar (con feedback UX real) un paso de pantalla completa o drawer para el checkout en mobile. Si se implementa:
- `role="dialog"`, `aria-modal="true"`, `aria-labelledby`
- Focus trap y cierre con Esc (Blazor no trae focus trap nativo)
- Scroll lock del fondo

### Referencias
- ARIA APG Dialog pattern: https://www.w3.org/WAI/ARIA/apg/patterns/dialog-modal/
- WCAG 2.2 SC 2.4.11: https://www.w3.org/WAI/WCAG22/Understanding/focus-not-obscured-minimum.html

Labels: enhancement, blazor, ux

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #80

### 2026-09-17 @Arggon
DECISION (producto, via coordinator): APARCADO hasta tener feedback UX real de checkout mobile (el item mismo lo condiciona). Re-evaluar con datos de abandono o feedback de clientes; si se implementa, seguir el patron dialog ARIA completo (focus trap, Esc, scroll lock) que el body detalla.

### 2026-09-18 @Arggon
Evaluación completada 2026-09-17 (decisión APARCADO registrada arriba): no se implementa fullscreen/drawer hasta tener feedback UX real o datos de abandono; si se retoma, seguir el patrón dialog ARIA del body. Issue GH #313 cerrado por decisión documentada.
