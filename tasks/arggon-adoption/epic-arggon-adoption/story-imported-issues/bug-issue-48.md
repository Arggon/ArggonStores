---
type: bug
status: in_progress
id: bug-issue-48
title: "issue #48: Web: endurecer sumas de carrito en UI contra datos craftados de localStorage (negativos/overflow)"
assignee: Arggon
branch: fix/bug-issue-48
parent: story-imported-issues
labels: [bug, priority-low, security]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T09:04:14.998Z"
issue: 48
worktree_path: /home/arggon/Projects/ArggonStores-am-bug-issue-48
---
### Problema
Los carritos se hidratan desde `localStorage` (`pos_cart`, `PosCartState.cs`) sin sanitización. Las sumas de stock reservado en la UI (p. ej. `UnitProductModal.razor` `inCartQty`, añadido en #283) no protegen contra datos craftados:

- Valores negativos de `Weight`/`Quantity` producen `inCartQty` negativo → `availableStock`/`maxQuantity` por encima del stock real (solo gating de UI; el servidor sigue validando).
- Sumas cercanas a `decimal.MaxValue` lanzan `OverflowException` en `Sum()`, y el cast `(int)Math.Floor(...)` desborda para sumas > `int.MaxValue` → crash del render (DoS self-client/kiosk).

### Impacto
Bajo: es gating de conveniencia del lado cliente; la validación de stock real está en el servidor (`SaleService`, `CartService`, specs `pos-stock-validation`/`pos-stock-atomic-deduction`).

### Solución propuesta
Clamp en la suma: `Math.Max(0, sum)` antes del floor y clamp del cast a `int.MaxValue` (o helper `TrySum`). Aplicarlo al helper compartido de la suma reservada (ver #357).

### Verificación
- bUnit: carrito con `Quantity = -5` no incrementa el stock disponible mostrado.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #48

### Acceptance
- [x] Clamp implemented centrally in `CartQuantityMath.SumFor` (src/shared/ArggonStores.Shared/Cart/CartQuantityMath.cs): negative sums floor at 0; accumulation saturates at `decimal.MaxValue` AND `decimal.MinValue` (bidirectional — two crafted `decimal.MinValue` lines would still throw OverflowException in a naive accumulation) instead of throwing `OverflowException`.
- [x] `SaleQuantity` per-line helper floors negatives at 0; XML docs updated (crafted-localStorage defense; server remains authoritative).
- [x] `(int)Math.Floor(...)` cast in UnitProductModal guarded with `Math.Clamp(..., 0m, int.MaxValue)`.
- [x] Consumer sweep: WeightEntryModal, Storefront.razor.cs GetWeightMax (decimals, already `Math.Max(0, ...)`), CheckoutFacade — no consumer depends on negative sums; no other raw casts on these sums.
- [x] 10 new tests in `tests/ArggonStores.Web.Tests/Helpers/CartQuantityMathTest.cs` (negatives → 0, mixed signs, near/many `decimal.MaxValue` no-throw, `decimal.MinValue` downward saturation + recovery, cast clamp); Web.Tests all green; root `dotnet build` clean.

### handoff 2026-09-17 @Arggon — next: Draft PR #172 open against dev (commits 6a7b2710 + b27358dd). Awaiting coordinator code review before merge. Clamp is bidirectional in SumFor; PosCartState.GetStockCap per-line (int) cast flagged as …
- branch: fix/bug-issue-48

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #172: el clamp central en SumFor quedo BIDIRECCIONAL - saturacion en decimal.MaxValue Y decimal.MinValue (dos lineas craftadas en MinValue igual lanzaban OverflowException: la acumulacion Corria por debajo del minimo), con guards estructurados para que MaxValue-line no desborde; Math.Max(0) final; la saturacion hacia abajo no latching (datos mixtos legitimos suman bien); cast de UnitProductModal protegido con Clamp. 24/24 CartQuantityMathTest (10 nuevos). Hallazgos archivados: PosCartState.GetStockCap tiene cast sin guardar sobre Stock craftado (misma clase, superficie POS) y las sumas de dinero de StorefrontCartState pueden OverflowException - follow-up archivado.
