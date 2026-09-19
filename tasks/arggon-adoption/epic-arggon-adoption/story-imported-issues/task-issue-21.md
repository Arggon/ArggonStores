---
type: task
status: in_progress
id: task-issue-21
title: "issue #21: Refactor: migrar ProductCard al primitivo UI/Card (duplica layout de card con clases crudas)"
assignee: Arggon
branch: feat/task-issue-21
parent: story-imported-issues
labels: [refactor]
created: "2026-09-16"
updated: "2026-09-18"
claimed_at: "2026-09-18T23:12:06.097Z"
issue: 21
worktree_path: /home/arggon/Projects/ArggonStores-task-issue-21
---
### Problema
`Components/ProductCard.razor` duplica el layout de card con clases Tailwind crudas (`rounded-[1.75rem] bg-surface-container-lowest p-8 shadow-md`) en lugar de usar el primitivo `Components/UI/Card.razor`, que ya centraliza el patrón (tokens `shadow-card`, parámetro `Hover`, clase `card-spring`).

Detectado en el code review de #297 (PR #398): cuando la card vuelva a ser interactiva (detalle de producto, ver follow-up de #297), NO re-implementar hover/cursor inline; usar el primitivo (SRP/DRY).

### Alcance
- [x] Migrar el contenedor de ProductCard a `UI/Card.razor`.
- [x] Evaluar token `shadow-card` vs `shadow-md` actual (relacionado con #324, unificación del idiom de hover de cards).
- [x] Sin cambios de comportamiento; bUnit existentes deben pasar.

### Acceptance
- [x] Contenedor renderizado por `UI/Card.razor` (`Radius="card"` = `rounded-card`, mismo 1.75rem que el `rounded-[1.75rem]` crudo); cero clases crudas de card duplicadas en ProductCard.
- [x] `shadow-card` adoptado en lugar de `shadow-md` (idiom unificado de #324).
- [x] `Hover="false"`: el lift de hover pertenece al wrapper `<a>` (cuando hay `Href`, task-issue-20); sin `Href` (hosts POS) el card es no-interactivo y no debe simular affordance. Hover en el primitivo duplicaría el transform del anchor.
- [x] Fidelidad visual preservada vía `Class="h-full p-8 border-none"` (padding y stretch originales; Card agrega un borde que el producto nunca tuvo).
- [x] El `<article data-testid="storefront-product-*">` semántico se preserva (contrato de ProductCardTest/StorefrontPageTest intacto, sin tocar tests).
- [x] Suite Web.Tests completa verde: 1384/1384.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #21

### 2026-09-18 @Arggon
Migración completada en feat/task-issue-21. Contenedor de ProductCard ahora es UI/Card.razor: Radius="card" (rounded-card = 1.75rem/28px, idéntico al rounded-[1.75rem] crudo), Class="h-full p-8 border-none" para fidelidad (Card agrega borde outline-variant/30 que el producto nunca tuvo; p-8 y stretch preservados). shadow-card reemplaza shadow-md (idiom #324). Hover="false": el card sin Href (hosts POS) es no-interactivo y no debe simular affordance (dc235c0); con Href el wrapper <a> ya tiene el lift truthful (hover:-translate-y-1) y Hover="true" del primitivo apilaría un segundo transform (hover:-translate-y-0.5 + shadow-card-hover + card-spring) duplicando el movimiento. El <article data-testid> semántico se mantiene como región interna: contrato de ProductCardTest/StorefrontPageTest intacto (tests sin cambios). Sin cambios de comportamiento. Suite Web.Tests: 1384/1384 verde. Para el smoke visual del review: radio 1.75rem, padding p-8, sombra ahora shadow-card (0 20px 40px primary 6%, más suave que shadow-md — cambio token deliberado), sin borde, lift de hover solo vía anchor.

### 2026-09-19 @Arggon
Review verdict (coordinator): APPROVED con smoke real. PR #450 — Hover=false correcto (no reintroduce la falsa affordance de dc235c0; el anchor es el único dueño del lift — sin doble transform); fidelidad via Radius=card + Class (border-none determinista en Tailwind v4); bonus: anchor tambien tokenizado a rounded-card. SMOKE (browser real, post-merge): wrapper con rounded-card=28px, padding 32px (p-8), borde none, shadow-card; 24 cards en la grilla; anchor con lift hover:-translate-y-1. Suite 1384/1384. Mergeado en dev. Issue GH #400 cerrado.
