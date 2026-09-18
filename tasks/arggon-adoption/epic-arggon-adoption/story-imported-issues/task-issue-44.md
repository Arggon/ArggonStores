---
type: task
status: in_progress
id: task-issue-44
title: "issue #44: StorefrontCartState: colapsar campos pending-intent en un record struct cuando se agregue un nuevo tipo de mutación"
assignee: Arggon
branch: feat/task-issue-44
parent: story-imported-issues
labels: [refactor]
created: "2026-09-16"
updated: "2026-09-18"
claimed_at: "2026-09-18T21:46:31.168Z"
issue: 44
worktree_path: /home/arggon/Projects/ArggonStores-task-issue-44
---
### Problema
`StorefrontCartState` mantiene campos paralelos de intent pendiente: `_pendingMutationKind` (CartMutationKind), `_pendingAddQuantityDelta`, `_pendingAddProductId`, `_pendingUpdateProductId` — cada uno con su propio comentario y sitio de reset (vía `finally`). Es correcto y está bien documentado, pero con cada nuevo tipo de mutación el patrón parallel-arrays crece y es propenso a olvidar un reset o un caso en el switch de merge.

### Propuesta
Cuando llegue el próximo `CartMutationKind`, colapsar en un único nullable record:

```csharp
private readonly record struct PendingMutation(
    CartMutationKind Kind, Guid? ProductId, decimal AddDelta);
private PendingMutation? _pendingMutation;
```

Un solo sitio de reset (`_pendingMutation = null`) y matching exhaustivo por `Kind`.

- [x] Implemented ahead of the next mutation kind (task-issue-44, 2026-09-18): collapsed into the nullable `PendingMutation` record struct (`Kind`, `ProductId`, `AddDelta`; null replaces the former `CartMutationKind.None`). Exhaustive `Kind` dispatch is a compile error, not just convention: `ArggonStores.Web.csproj` promotes CS8509 to an error.

### Acceptance
- [x] Single reset site: the sync-core `finally` reset collapses to one statement (`_pendingMutation = null`); the deliberate identity clear in `ClearCartAfterOrder` is kept so state effects stay identical.
- [x] Exhaustive `Kind` matching: the 409 conflict merge, the non-409 line-error attribution, and the pending-delta grid snap dispatch through switches with no `default` arm; a new `CartMutationKind` breaks compilation until each site decides its semantics (verified by temporarily adding a member: `error CS8509` at both switch expressions).
- [x] Full suite green: 1371/1371 passed (`dotnet test tests/ArggonStores.Web.Tests`; run serialized via runsettings — see item comment for the pre-existing parallel-run hang).
- [x] No behavior change: all pre-existing tests pass unmodified (they never touched the private fields; only mechanical translation of set/reset/read sites).

### Refs
- Code review de calidad del PR de #286 (nit, deferido a propósito — no hacer churn en ese PR)

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #44

### 2026-09-18 @Arggon
Implemented on feat/task-issue-44 (PR to dev pending). Structure: the four parallel pending-intent fields (_pendingMutationKind/_pendingAddQuantityDelta/_pendingAddProductId/_pendingUpdateProductId) are collapsed into the nullable readonly record struct PendingMutation(CartMutationKind Kind, Guid? ProductId, decimal AddDelta) from the proposal; CartMutationKind.None removed — null IS the no-intent state. Resets: previously 4 statements in the sync-core finally + a separate None reset in ClearCartAfterOrder; now one statement (_pendingMutation = null) in the finally, plus the deliberate identity clear in ClearCartAfterOrder kept for identical state effects. Consumers: 409 conflict merge, non-409 line-error attribution, and pending-delta grid snap all dispatch through exhaustive switches with no default arm. Enforcement: switch expressions over enums only WARN on a missing member (CS8509), so ArggonStores.Web.csproj promotes CS8509 to a compile error (zero occurrences before; verified by temporarily adding a Delete member -> error CS8509 at both switch expressions, then reverted). Deliberate scope decision: _deletePending stays OUTSIDE the struct — unlike the mutation intent it survives across syncs until a confirmed delete outcome (upsert success / 404); folding it in would change its lifecycle. Tests: full Web.Tests suite 1371/1371 passed, zero test changes (fields were private; only RateLimitedUntil internals were used and untouched). Pre-existing environment finding (NOT introduced here, reproduced 3x on the pristine tree before any edit): the full parallel test run deadlocks partway (~660 tests, testhost ~10s CPU then idle); running serialized (xUnit MaxParallelThreads=1 via runsettings) the whole suite passes in ~11-17s. Worth a follow-up item if it reproduces on other machines; I did not file it per subagent rules.

### 2026-09-18 @Arggon
Review verdict (coordinator): APPROVED. PR #447 — single reset site verificado; switches exhaustivos sin default con CS8509 promovido a error en el csproj (verificacion empirica del agente: miembro temporal Delete rompe build en ambos switches — el valor real del refactor); null reemplaza CartMutationKind.None; _deletePending fuera del struct justificado (ciclo de vida distinto: sobrevive syncs hasta delete confirmado). Suite verificada por mi en su worktree: 1371/1371 en 4s. Hallazgo del stall paralelo fileado como bug-webtests-parallel-stall-under-load. Mergeado en dev. Issue GH #366 cerrado.
