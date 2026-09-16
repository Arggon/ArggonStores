---
type: task
status: todo
id: task-issue-44
title: "issue #44: StorefrontCartState: colapsar campos pending-intent en un record struct cuando se agregue un nuevo tipo de mutación"
parent: story-imported-issues
labels: [refactor]
created: "2026-09-16"
updated: "2026-09-16"
issue: 44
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

### Refs
- Code review de calidad del PR de #286 (nit, deferido a propósito — no hacer churn en ese PR)

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #44
