---
type: task
status: in_progress
id: task-issue-5
title: "issue #5: Web: componente compartido StoreNotFoundEmptyState (duplica Icon/Title/Description entre Storefront y StoreDetail)"
assignee: Arggon
branch: feat/task-issue-5
parent: story-imported-issues
labels: [blazor, priority-low, refactor]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T15:34:42.404Z"
issue: 5
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-5
---
Follow-up del review de calidad de #305 (PR #421, hallazgo n2).

`Storefront.razor` y `Marketplace/StoreDetail.razor` renderizan el mismo estado con literales duplicados:

```razor
<EmptyState Icon="store_off" Title="Tienda no encontrada" Description="La tienda que buscas no existe o no está disponible." />
```

## Propuesta

- [x] Extraer `StoreNotFoundEmptyState` (wrapper parameterless de `EmptyState`) o constantes compartidas, para que el copy viva en un solo lugar
- [x] Reemplazar los 2+ sitios de uso

## Acceptance

- `StoreNotFoundEmptyState.razor` created in `src/blazor/ArggonStores.Web/Components/UI/` (namespace `ArggonStores.Web.Components.UI`, same as `EmptyState`, so no new `@using` is needed): parameterless wrapper rendering `EmptyState` with the single copy `store_off` / "Tienda no encontrada" / "La tienda que buscas no existe o no está disponible."
- Replaced sites: `Pages/Storefront.razor` (storeNotFound branch) and `Pages/Marketplace/StoreDetail.razor` (not-found branch). `Storefront.razor.cs` untouched; sites needing different copy keep using `EmptyState` directly.
- Selector changes: none. bUnit asserts on rendered markup strings, which pass through the component boundary unchanged (`StorefrontNotFoundStateTest` green as-is).
- New test: `tests/ArggonStores.Web.Tests/Components/UI/StoreNotFoundEmptyStateTest.cs` pins the shared copy.
- Verify: `dotnet build ArggonStores.slnx` 0 errors; `dotnet test tests/ArggonStores.Web.Tests` → 1239 passed / 0 failed; `dotnet format --verify-no-changes` clean on Web + Web.Tests.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #5

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #189: la duplicacion eran exactamente 2 sitios con la MISMA linea EmptyState (Storefront + StoreDetail); wrapper parameterless StoreNotFoundEmptyState sobre el EmptyState existente (copyp en un solo lugar); markup identico atravesando el boundary - cero cambios de selectores; Storefront.razor.cs intacto (seam y sweep). Test propio que pinea el copy compartido. 1239/1239.
