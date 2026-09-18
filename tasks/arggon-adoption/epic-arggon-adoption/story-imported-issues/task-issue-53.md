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

### Acceptance
- [x] Rutas nuevas `/privacy` y `/terms` (legal) y `/help` y `/contact` (soporte): páginas Blazor estáticas con `PublicLayout` en `Pages/Public/` (`Privacy.razor`, `Terms.razor`, `HelpCenter.razor`, `Contact.razor`).
- [x] Footer de `PublicLayout.razor` re-enlazado: secciones "Soporte" (Centro de Ayuda → `/help`, Contacto → `/contact`) y "Legal" (Privacidad → `/privacy`, Términos → `/terms`) re-incorporadas en un solo change, sin `href="#"`.
- [x] Grid del footer de vuelta a 4 columnas responsive (`grid-cols-1 sm:grid-cols-2 lg:grid-cols-4`).
- [x] Contenido marco realista en español, sin datos legales vinculantes: aviso visible "sujeto a revisión legal" + comentarios `TODO(legal)`/`TODO(business)`; canales de contacto sin datos definitivos marcados "por definir" (el dominio no tiene datos de contacto a nivel plataforma; los campos de Store son por-tienda).
- [x] Help Center cubre los temas reales del dominio grocery: pedidos, pagos (Mercado Pago), envíos/retiros (Delivery / Retiro en tienda, opciones reales del checkout) y devoluciones.
- [x] Tests bUnit: `PublicSupportPagesTest` (8 tests, render + secciones clave de las 4 páginas) y 3 tests nuevos en `PublicLayoutTest` (footer enlaza las 4 rutas, sin anchors muertos, grid 4 columnas). Suite completa verde: 1382/1382.
- [x] Spec revisado (`docs/specs/spec-ui-layout-system-135.md`): ninguna afirmación queda falsa — "no dead links / every link points to an existing page" se cumple mejor que antes; no requiere cambios.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #53

### 2026-09-18 @Arggon
Implemented in worktree feat/task-issue-53 (PR refs issue #352 / #53).

Scope shipped in one change, per the archived 2026-09-10-fix-public-layout-footer-dead-links note:
- New static pages under Pages/Public/ using PublicLayout and design tokens only: /privacy (Privacy.razor), /terms (Terms.razor), /help (HelpCenter.razor), /contact (Contact.razor). Deliberately NOT tagged [MarketplaceRoute] so footer links stay valid when the marketplace flag is off.
- PublicLayout footer: Support (Centro de Ayuda, Contacto) and Legal (Privacidad, Términos) sections reintroduced together; grid back to 4 columns responsive (1 / sm:2 / lg:4).
- Content decisions: framework copy in Spanish, no binding legal data. Signaled placeholders: visible 'sujeto a revisión legal' notice on both legal pages, TODO(legal)/TODO(business) HTML comments, and undefined contact channels marked 'por definir' (domain has per-store contact data only, no platform-level business channels). Help Center answers reflect real storefront behavior (Delivery/Pickup fulfillment, Mercado Pago card processing).
- Tests: PublicSupportPagesTest (8 render tests) + 3 new PublicLayoutTest footer tests (4 links present even with flag off, no dead anchors, responsive grid). Full Web suite green: 1382/1382.
- Spec docs/specs/spec-ui-layout-system-135.md reviewed: no statement became false (no-dead-links requirement now satisfied more strongly); left unchanged.
- Out of scope / follow-ups (not filed per subagent rules): replace signaled placeholders when Legal/business define real data; visible production pages should not ship 'por definir' forever.

### 2026-09-18 @Arggon
Review verdict (coordinator): APPROVED con smoke. PR #446 — 4 páginas (/privacy /terms /help /contact) con tokens del design system (cero colores crudos, verificado), 30 marcadores TODO(legal)/TODO(business) señalizados + aviso visible 'sujeto a revisión legal', footer a 4 columnas con las secciones Soporte+Legal en un solo change (criterio del change archivado); rutas sin MarketplaceRoute a propósito (documentado). Suite 1382/1382 + SMOKE browser real: 4 páginas renderizan con h1 correctos y 0 errores de consola; footer público muestra los 4 links (verificado en DOM). Mergeado en dev. Issue GH #352 cerrado.
