---
type: task
status: in_progress
id: task-issue-62
title: "issue #62: Tests: data-testid para el botón 'Finalizar Compra' del drawer del carrito (selector de texto frágil)"
assignee: Arggon
branch: feat/task-issue-62
parent: story-imported-issues
labels: [enhancement, blazor, priority-low]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T15:05:58.320Z"
issue: 62
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-62
---
### Problema
El botón que abre el formulario de checkout en `Storefront.razor` (~línea 392–394) no tiene `data-testid`; `StorefrontCheckoutAccessibilityTests` (y futuros tests) lo localizan con `role+HasText("Finalizar Compra")`, que se rompe si cambia el copy. Mismo patrón que #318.

### Solución propuesta
Agregar `data-testid="checkout-open"` al botón y usarlo en los tests.

### Verificación
`dotnet test tests/ArggonStores.E2E.Tests --filter CheckoutAccessibility`

### Acceptance
- [x] The cart drawer "Finalizar Compra" trigger in `StorefrontCartAside.razor` carries `data-testid="checkout-open"` (the button moved from `Storefront.razor` into the cart aside component since the issue was filed).
- [x] `StorefrontTestFixtures.CheckoutButton` / `ClickCheckoutButton` (PR #163 helpers) locate the trigger via `[data-testid='checkout-open']` — the fragile `TextContent.Contains("Finalizar Compra")` predicate is gone from the fixture.
- [x] `StorefrontCheckoutAccessibilityTests` uses `Page.GetByTestId("checkout-open")` instead of role+HasText.
- [x] No remaining text-based "Finalizar Compra" selectors in `tests/` (swept).
- [x] `spec-e2e-testing-050.md` storefront stable-selectors scenario names the checkout trigger.
- [x] `dotnet build` green; `tests/ArggonStores.Web.Tests` 1188/1188 passed; `dotnet test tests/ArggonStores.E2E.Tests --filter CheckoutAccessibility` 1/1 passed.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #62

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #185: testid checkout-open (familia checkout-* existente), fragilidad removida en la FUENTE (fixture CheckoutButton/ClickCheckoutButton de #163 - 6 tests heredan sin cambios) + el selector directo del test E2E de accesibilidad migrado a GetByTestId; gap de compliance cerrado en spec-e2e-testing-050 (que ya SHALL-mandaba testids en storefront). Sweep sin selectores de texto restantes. 1188/1188 + E2E 1/1.
