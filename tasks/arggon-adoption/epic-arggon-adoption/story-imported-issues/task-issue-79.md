---
type: task
status: todo
id: task-issue-79
title: "issue #79: Blazor: extraer helper reutilizable para patrón pending-focus + FocusAsync en OnAfterRenderAsync"
parent: story-imported-issues
labels: [blazor, refactor]
created: "2026-09-16"
updated: "2026-09-16"
issue: 79
---
### Contexto
Follow-up del code review de #269 (PR #312). El patrón "flag pendiente + `FocusAsync()` en `OnAfterRenderAsync`" ya se repite en 4 lugares (modales de Inventory y Storefront checkout). Es aceptable bajo YAGNI porque los disparadores difieren, pero si aparece un 5.º caso conviene extraer un helper (p. ej. `FocusOnRender.razor` o extensión sobre `ElementReference`).

### Criterio
- Al 5.º uso del patrón, extraer y migrar los existentes.
- Mantener el reset del flag antes del `await` (evita doble invocación).

Labels: refactor, blazor

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #79
