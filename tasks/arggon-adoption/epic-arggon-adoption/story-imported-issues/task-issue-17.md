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
- [x] Test bUnit de `Homepage`: render básico y click en el botón \"Explorar Tiendas\" dispara la navegación/búsqueda esperada.
- [x] Test bUnit de `CreateStore`: render básico, submit deshabilitado mientras `isLoading` (usa el guard de `OnClick` restaurado en #299) y submit dispara `Submit`.
- [x] Registrar el patrón: los tests de wiring a nivel componente (`Click_WithOnClickParameter_InvokesCallback` en `ButtonTest.cs`) cubren el mecanismo; estos tests cubren que las **páginas** usan el patrón correcto.

### Contexto
- El gap es similar al ya trackeado para Storefront (#405, #315): falta una base común de setup DI para renderizar páginas completas en bUnit — considerar construir sobre esa base.
- Los mocks/servicios requeridos por ambas páginas son subset de los que ya usa `StorefrontCartCheckoutButtonTest.cs`.

### Acceptance
- [x] `tests/ArggonStores.Web.Tests/Pages/MarketplaceHomepageTest.cs` (3 tests): render básico; click "Explorar Tiendas" con búsqueda navega a `marketplace/stores?search=...`; con búsqueda vacía navega a `marketplace/stores`.
- [x] `tests/ArggonStores.Web.Tests/Pages/MarketplaceCreateStoreTest.cs` (3 tests): render básico; submit deshabilitado mientras `isLoading` vía el guard `Loading` de Button; submit llama `RegisterStoreAsync` y navega al detalle de la tienda.
- [x] Wiring fix requerido: `CreateStore.razor` no pasaba `Loading="isLoading"` al `<Button>` (el guard de #299 nunca se activaba) — añadido; el test falla sin el fix (verificado).
- [x] Patrón registrado en los doc-comments de ambos tests: `ButtonTest.cs` cubre el mecanismo del guard; estos tests cubren que las páginas lo conectan bien.
- [x] `dotnet build` root ok; suite `ArggonStores.Web.Tests` 934/934 verde.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #17

### 2026-09-17 @Arggon
Implementado en PR #133 (draft, base dev). Hallazgo clave: CreateStore.razor NO pasaba Loading=is_loading al <Button> (el guard OnClick restaurado en #299 nunca se activaba; doble-submit posible). Se añadió el wiring y el test Submit_DisabledWhileLoading_ThroughButtonOnClickGuard falla sin él (verificado revertiendo). Patrón registrado en doc-comments de ambos tests: ButtonTest.cs cubre el mecanismo del guard; MarketplaceHomepageTest/MarketplaceCreateStoreTest cubren el wiring de las páginas. Suite Web.Tests 934/934 verde.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #133 — con fix de página incluido: CreateStore NO pasaba Loading al <Button>, así que el guard anti-doble-submit de #299 nunca estaba activo (doble submit posible durante RegisterStoreAsync en vuelo); una línea + test que falla sin el fix. 6 tests nuevos (render, navegación Explorar Tiendas con/sin search, guard, submit happy). Patrón registrado: ButtonTest cubre el mecanismo, estos cubren el wiring de las páginas. 934/934.
