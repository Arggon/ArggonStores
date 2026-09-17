---
type: task
status: in_progress
id: task-issue-77
title: "issue #77: Storefront: breakdown de IVA por tasa en el resumen del carrito (IVA 13%: $X / IVA 21%: $Y)"
assignee: Arggon
branch: feat/task-issue-77
parent: story-imported-issues
labels: [enhancement, blazor]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T02:21:41.309Z"
issue: 77
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-77
---
### Contexto
Con #271 el resumen del carrito pasó a una etiqueta genérica "IVA" (monto correcto vía `GetTaxTotal()`), porque los productos pueden tener tasas distintas y la tasa efectiva no tiene significado legal. Quedó como enhancement futuro mostrar el desglose por tasa.

### Propuesta
Agrupar las líneas del carrito por `TaxRate` y renderizar una fila por tasa cuando haya más de una (ej. `IVA 13%: $1.30`, `IVA 21%: $2.10`); con una sola tasa mantener la fila simple actual. La suma debe seguir siendo exactamente `GetTaxTotal()`.

### Referencias
- BigCommerce: "Show each tax rate individually" como alternativa al summarized line item — https://support.bigcommerce.com/s/article/Tax-Overview
- Análisis completo en el comentario de #271.

### Verificación
- bUnit: carrito con tasas mixtas muestra una fila por tasa cuya suma es GetTaxTotal(); carrito con tasa única muestra una sola fila.

### Acceptance
- [x] Tasas mixtas: filas `IVA 13%: $1.30` / `IVA 21%: $2.10`, orden ascendente, suma exacta = GetTaxTotal() (StorefrontCartAsideTaxBreakdownTest.MixedRates_RendersOneRowPerRate_Ascending_SummingToTaxTotal; StorefrontPageTest.CartSummary_MixedTaxRates_ShowsPerRateIvaBreakdown).
- [x] Tasa única: fila simple `IVA` sin porcentaje (SingleRate_KeepsSimpleIvaRow_WithoutPercentage).
- [x] IVA cero: fila simple con $0.00 (ZeroTax_KeepsSimpleIvaRow_WithZeroAmount).
- [x] Redondeo: cada grupo se redondea (2 dec., AwayFromZero, misma convención que RoundMoney) y el último grupo absorbe el residuo (MixedRates_GroupRoundingResidual_AbsorbedByLastGroup).
- [x] `dotnet build` (slnx raíz): 0 errores; `dotnet test tests/ArggonStores.Web.Tests`: 979/979 verdes.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #77

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #150: breakdown por tasa ascendente (IVA 13%/21%) con data-testid por tasa; suma por grupos con redondeo 2dp AwayFromZero y el residual absorbido por el último grupo para que las filas sumen EXACTAMENTE GetTaxTotal (sin recomputar impuestos client-side); tasa única conserva la fila simple según el body. 4 tests bUnit nuevos incl. caso de residual. 979/979.
