---
type: task
status: todo
id: task-issue-62
title: "issue #62: Tests: data-testid para el botón 'Finalizar Compra' del drawer del carrito (selector de texto frágil)"
parent: story-imported-issues
labels: [enhancement, blazor, priority-low]
created: "2026-09-16"
updated: "2026-09-16"
issue: 62
---
### Problema
El botón que abre el formulario de checkout en `Storefront.razor` (~línea 392–394) no tiene `data-testid`; `StorefrontCheckoutAccessibilityTests` (y futuros tests) lo localizan con `role+HasText("Finalizar Compra")`, que se rompe si cambia el copy. Mismo patrón que #318.

### Solución propuesta
Agregar `data-testid="checkout-open"` al botón y usarlo en los tests.

### Verificación
`dotnet test tests/ArggonStores.E2E.Tests --filter CheckoutAccessibility`

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #62
