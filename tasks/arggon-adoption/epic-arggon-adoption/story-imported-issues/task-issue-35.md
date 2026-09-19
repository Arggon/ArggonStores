---
type: task
status: in_progress
id: task-issue-35
title: "issue #35: Tests: polish StorefrontTestFixtures API (options enum, constants, conventions)"
assignee: Arggon
branch: feat/task-issue-35
parent: story-imported-issues
labels: []
created: "2026-09-16"
updated: "2026-09-18"
claimed_at: "2026-09-18T23:12:09.040Z"
issue: 35
worktree_path: /home/arggon/Projects/ArggonStores-task-issue-35
---
Follow-up of #289 (PR #378). Non-blocking review notes on `tests/ArggonStores.Web.Tests/Common/StorefrontTestFixtures.cs`:

1. `withUpdateSemantics` bool flag bifurcates construction; prefer explicit factories (`CreateCartState` / `CreateCartStateBare`) or an options enum before a third mode appears.
2. Magic unit-type strings ("Weight"/"Unit") duplicate `CartItem.UnitTypeUnit/UnitTypeWeight` constants in `src/shared` — reuse them.
3. `MakeItem` hardcodes `TaxRate=0.13m`; add optional `taxRate` param like `MakeProduct`.
4. Unify `using static` vs qualified `StorefrontTestFixtures.` convention across test classes.
5. Consider moving `RemoveItem` (+ OnChange raise) into the factory with an optional hook; `StorefrontCartLineRemoveTest` and `StorefrontCartSyncErrorTest` still duplicate it.
6. `MakeCategory(string name, Guid? id)` param order differs from `MakeProduct/MakeItem (Guid? id, string name)` — align.
7. Minor: explicit `using Moq; using Bunit;` in the fixture instead of relying on global usings; `GetTotal()` as `GetSubTotal()+GetTaxTotal()` instead of a second Sum.

Each item is small; can land as one polish change with `dotnet test tests/ArggonStores.Web.Tests` + `dotnet format --verify-no-changes`.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #35

### Acceptance
- [x] Ítem 5: `RemoveItem` (+ raise de OnChange) migrado a la factory con hook opcional `onLineRemoved<Guid>` — `StorefrontCartLineRemoveTest` y `StorefrontCartSyncErrorTest` ya no lo duplican (el SyncError usa `RemoveItemSemantics` + hook de limpieza de `_lineErrors`; las semánticas custom de error quedan locales como corresponde).
- [x] Firma clara: `CreateCartState(List, CartStateMockOptions, Action<Guid>?)` con `[Flags]` enum (`None`/`UpdateQuantitySemantics`/`RemoveItemSemantics`/`Default`) — el bool `withUpdateSemantics` ya no bifurca la construcción.
- [x] Ítem 6: `MakeCategory` alineada al orden `(Guid? id, string name)` de MakeProduct/MakeItem.
- [x] Ítem 7: `using Moq; using Bunit;` explícitos en el fixture; `GetTotal()` como `GetSubTotal()+GetTaxTotal()`; magic strings `"Unit"`/`"Weight"` a constants.
- [x] Gates: suite Web completa 1384/1384 + `dotnet format --verify-no-changes` exit 0.

### 2026-09-19 @Arggon
Completado por el coordinator tras muerte del agente por usage limit (2 commits previos del agente + WIP terminado aqui). Hallazgo del review: el WIP pasaba CartStateMockOptions.None esperando el hook onLineRemoved — el setup de RemoveItem solo se instala con RemoveItemSemantics; corregido (3 tests del SyncErrorTest fallaban por eso). Diseño final: [Flags] enum None/UpdateQuantitySemantics/RemoveItemSemantics/Default + hook post-removal pre-OnChange. Suite 1384/1384 + format limpio. Acceptance completada en el md.

### 2026-09-19 @Arggon
Review verdict (coordinator): APPROVED. PR #452 — diseno [Flags] + hook onLineRemoved correcto (post-removal, pre-OnChange); bug del WIP corregido en review (None vs RemoveItemSemantics: 3 tests fallaban); consumers migrados sin duplicacion; items 6 y 7 del md completos; suite 1384/1384 + format limpio. Agente original murio por usage limit a mitad del item 5; trabajo rescatado y terminado por el coordinator (commits incrementales del agente preservados). Mergeado en dev. Issue GH #380 cerrado.
