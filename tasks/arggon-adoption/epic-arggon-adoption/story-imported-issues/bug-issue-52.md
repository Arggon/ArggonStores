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

### Acceptance

**Token elegido:** `on-dark-muted` = `#94a3b8` (nuevo `@theme` token en `Styles/app.css`), utility `text-on-dark-muted`.

**Auditoría (ratio = white@α mezclado sobre el fondo real, WCAG 2.1 relative luminance):**

| Uso (antes) | Fondo real | Ratio antes | Ratio después (`#94a3b8`) |
|---|---|---|---|
| `PublicLayout.razor:96` copyright `text-white/30` | chrome-dark-hover `#1e293b` | 2.65 | 5.71 |
| `PublicLayout.razor:76` tagline `text-white/40` | chrome-dark-hover | 3.61 | 5.71 |
| `PublicLayout.razor:84,87,90` links footer `text-white/40` | chrome-dark-hover | 3.61 | 5.71 |
| `PosLayout.razor:74` copyright `text-white/30` | chrome-dark `#0f172a` | 2.69 | 6.96 |
| `ManagerLayout.razor:105` copyright `text-white/30` | chrome-dark | 2.69 | 6.96 |
| `PendingOrdersSidebar.razor:27,45,58` empty/id/hora `text-white/40` | chrome-dark / chrome-dark-hover (tarjetas) | 3.80 / 3.61 | 6.96 / 5.71 |

**Llamadas WCAG (no cambiados):** `ManagerLayout.razor:82` `text-white/20` es control deshabilitado (excepción 1.4.3); botones interactivos `text-white/50` (5.23/4.79:1) pasan; `text-white/60+` y `hover:text-white/80` pasan; iconos decorativos exempt. `Login.razor` no usa `/30`–`/40` (usa `text-on-dark/50` = 5.23:1, ok).

**DESIGN.md:** fila nueva en Core Tokens + regla AA para texto secundario sobre chrome oscuro.

**Tests:** 2 tests bUnit nuevos (PublicLayoutTest, PendingOrdersSidebarTest) que afirman `text-on-dark-muted` presente y `/30`–`/40` ausentes — 11/11 pasan. Confirmación visual fuera de alcance.

### 2026-09-16 @Arggon
Review verdict (coordinator): APPROVED. PR #119: auditoría con ratios medidos (white/30 = 2.65-2.69 fail; white/40 = 3.61-3.80 fail) → nuevo token semántico on-dark-muted #94a3b8 (5.71:1 sobre chrome-dark-hover, 6.96:1 sobre chrome-dark) en vez de subir opacidad (white/50 solo llega a 4.29:1 — la premisa del bump simple era insuficiente). Exenciones WCAG correctas (disabled 1.4.3, /50 interactivos pasan). Login.razor no tenía usos /30-/40 (premisa parcialmente incorrecta en el body). DESIGN.md actualizado con token + regla AA. 2 tests bUnit de regresión.
