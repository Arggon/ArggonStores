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
