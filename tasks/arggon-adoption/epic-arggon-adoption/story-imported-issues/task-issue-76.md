---
type: task
status: in_progress
id: task-issue-76
title: "issue #76: Tests: selector robusto para la etiqueta de IVA del carrito (data-testid en vez de clase Tailwind)"
assignee: Arggon
parent: story-imported-issues
labels: [blazor, tests]
created: "2026-09-16"
updated: "2026-09-18"
claimed_at: "2026-09-18T03:30:57.464Z"
issue: 76
---
### Contexto
El test `CartSummary_MixedTaxRates_ShowsGenericIvaLabel_AndPerProductTaxSum` (StorefrontPageTest.cs) localiza la etiqueta de impuesto vía `span.text-on-surface-variant` — un selector acoplado a clases de estilo Tailwind. Si se agrega otro span muted con "IVA" (ej. tooltip), el `.Single()` fallaría o asertaría el elemento equivocado. El repo ya usa el patrón `data-testid` (ej. `data-testid="storefront-pagination"` en Storefront.razor).

### Propuesta
- Agregar `data-testid="cart-tax-label"` al span de la etiqueta de impuesto en Storefront.razor.
- Actualizar el test para usar ese selector.

Detectado en code review del PR #316.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #76

### 2026-09-18 @Arggon
Resuelto en la migración: el markup expone data-testid por tasa (StorefrontCartAside.razor:128) y los tests usan [data-testid^='cart-tax-rate-'] (StorefrontPageTest.cs:516, StorefrontCartAsideTaxBreakdownTest) — variante del data-testid='cart-tax-label' propuesto, adaptada al breakdown por tasa de #317. Issue GH #318 cerrado.
