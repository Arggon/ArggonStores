---
type: task
status: in_progress
id: task-issue-17
title: "issue #17: Tests: cobertura bUnit de Marketplace/Homepage y CreateStore (el gap que ocultó la regresión de #299)"
assignee: Arggon
branch: feat/task-issue-17
parent: story-imported-issues
labels: [blazor, priority-medium, tests, ecommerce]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T00:19:08.979Z"
issue: 17
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-17
---
### Problema
Durante #299 (PR #406) la validación detectó que `Marketplace/Homepage.razor` y `Marketplace/CreateStore.razor` splatteaban un `onclick` a `<Button>` vía `@onclick` (en componentes cae como atributo en `CaptureUnmatchedValues`). La suite pasó 777/777 **sin detectarlo**: ningún test bUnit renderiza esas dos páginas, así que la regresión solo se encontró por grep manual (tarea 3.3 del change).

### Tareas
- [ ] Test bUnit de `Homepage`: render básico y click en el botón \"Explorar Tiendas\" dispara la navegación/búsqueda esperada.
- [ ] Test bUnit de `CreateStore`: render básico, submit deshabilitado mientras `isLoading` (usa el guard de `OnClick` restaurado en #299) y submit dispara `Submit`.
- [ ] Registrar el patrón: los tests de wiring a nivel componente (`Click_WithOnClickParameter_InvokesCallback` en `ButtonTest.cs`) cubren el mecanismo; estos tests cubren que las **páginas** usan el patrón correcto.

### Contexto
- El gap es similar al ya trackeado para Storefront (#405, #315): falta una base común de setup DI para renderizar páginas completas en bUnit — considerar construir sobre esa base.
- Los mocks/servicios requeridos por ambas páginas son subset de los que ya usa `StorefrontCartCheckoutButtonTest.cs`.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #17
