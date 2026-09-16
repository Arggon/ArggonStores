---
type: task
status: todo
id: task-issue-5
title: "issue #5: Web: componente compartido StoreNotFoundEmptyState (duplica Icon/Title/Description entre Storefront y StoreDetail)"
parent: story-imported-issues
labels: [blazor, priority-low, refactor]
created: "2026-09-16"
updated: "2026-09-16"
issue: 5
---
Follow-up del review de calidad de #305 (PR #421, hallazgo n2).

`Storefront.razor` y `Marketplace/StoreDetail.razor` renderizan el mismo estado con literales duplicados:

```razor
<EmptyState Icon="store_off" Title="Tienda no encontrada" Description="La tienda que buscas no existe o no está disponible." />
```

## Propuesta

- [ ] Extraer `StoreNotFoundEmptyState` (wrapper parameterless de `EmptyState`) o constantes compartidas, para que el copy viva en un solo lugar
- [ ] Reemplazar los 2+ sitios de uso

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #5
