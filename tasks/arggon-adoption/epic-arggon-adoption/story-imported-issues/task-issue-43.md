---
type: task
status: in_progress
id: task-issue-43
title: "issue #43: StorefrontCartAside: extraer lista de líneas y live-region announcer"
assignee: Arggon
branch: feat/task-issue-43
parent: story-imported-issues
labels: [refactor]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T15:33:42.908Z"
issue: 43
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-43
---
Follow-up from the #287 code review (SRP/escalabilidad).

`StorefrontCartAside.razor.cs` (~160 líneas) quedó como un monolito movido: header/badge, live region, sync indicator, saludo de cliente, errores por línea, líneas, totales, trigger de checkout y 3 suscripciones (Cart/CustomerSession/Toast).

**Proposal:** antes de la próxima feature sobre el carrito, extraer `StorefrontCartLines` (render de líneas con errores y controles de cantidad) y un announcer pequeño para la live region, dejando el aside como contenedor de layout.

## Acceptance

- [x] `StorefrontCartLines` extracted: renders the lines (emoji + name, QuantityStepper, per-line total, remove control) plus per-line sync-error banners with "Ajustar"/"Eliminar artículo"; explicit parameters (Lines, LineErrors, CurrencySymbol, CategoryLookup) and EventCallback-only child→parent (OnQuantityChanged, OnRemoveLine, OnAdjustLineError).
- [x] Live-region announcer extracted as `StorefrontCartLiveRegion` (sr-only `aria-live` div, `role="status"` + `role="alert"` spans, stable `cart-live-region` testid); the aside keeps the diff logic (CartLiveRegionAnnouncer) and fills the parameters.
- [x] `StorefrontCartAside` is the layout container: header/badge, sync indicator, customer blocks, cart-level error, undo bar, totals/tax breakdown, checkout trigger; the cart-state subscription stays on the aside.
- [x] Rendered markup parity verified with a bUnit dump (empty cart + 2-line cart with mixed tax rates): content-identical (all testids/attributes preserved); only inter-element indentation and bUnit render-tree handler ids differ.
- [x] Existing tests pass UNCHANGED (StorefrontCartAsideTaxBreakdownTest, StorefrontCartAsideRetryTest, StorefrontCartAsideUndoTimerTest, StorefrontCartUndoTest, StorefrontCartLineRemoveTest, StorefrontCartSyncErrorTest, StorefrontPageTest, ...).
- [x] `dotnet build` green at root; `dotnet test tests/ArggonStores.Web.Tests` all green.

---

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #43

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #193: extraccion con verificacion de paridad exemplary - capturo el markup renderizado bUnit ANTES (probe temporal, 2 escenarios), refactorizo, y difio normalizado despues: contenido identico (solo indentacion que colapsa y blazor:onclick=N del runtime); data-testids preservados. StorefrontCartLines (lineas + banners por linea con Ajustar/Eliminar) y StorefrontCartLiveRegion (role status/alert) como hijos; el aside queda como contenedor (header, sync, customer blocks, undo, totals, checkout trigger). Suites existentes SIN cambios: 1253/1253. Hallazgo archivado: Components/AGENTS.md stale (dice que solo 2 componentes usan code-behind - la carpeta Storefront es uniforme .razor+.razor.cs con cobertura).
