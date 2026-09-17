---
type: task
status: in_progress
id: task-issue-81
title: "issue #81: Test: cobertura bUnit de URL-sync y clamp de página en storefront"
assignee: Arggon
branch: feat/task-issue-81
parent: story-imported-issues
labels: [blazor, tests]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T02:21:40.924Z"
issue: 81
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-81
---
Follow-up de #268 (PR #307).

La sincronización de `?page=` con la URL quedó cubierta solo por smoke manual de Playwright. Agregar tests bUnit para:

- `ReadPageFromUri`: deep link `?page=3`, valores no numéricos/cero/negativos → página 1
- `SyncPageToUrl`: push para cambios de página del usuario, replace para resets programáticos (búsqueda/categoría/clamp), preservación de otros query params y fragmento
- `HandleLocationChanged`: back/forward restauran la página; propia navegación no dispara doble carga
- Clamp post-carga cuando `page > TotalPages` (deep link fuera de rango), sin loop

bUnit `NavigationManager` soporta simular navegación; es directamente testeable.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #81

### 2026-09-16 @Arggon
Specs citadas (migración OpenSpec → docs/specs/): **spec-storefront-catalog-pagination-119** (URL-sync y clamp de página en el catálogo storefront — el comportamiento a cubrir) y **spec-bunit-component-tests-019** (convenciones de la suite bUnit donde van estos tests). Este item es el ex change proposal openspec `add-storefront-url-sync-bunit-coverage`; el proposal nunca llegó al árbol de este fork (master/dev solo tienen changes/archive) y vivía como issue #81, por eso se trackedea aquí.

### 2026-09-17 @Arggon
Acceptance — escenarios → tests (nuevo archivo `tests/ArggonStores.Web.Tests/Pages/StorefrontUrlSyncTest.cs`, 13 tests, todo en verde):

- `ReadPageFromUri` deep link `?page=3` → `DeepLink_Page3_LoadsPage3`
- `ReadPageFromUri` valores no numéricos/cero/negativos/overflow/vacío → página 1 → `DeepLink_InvalidPageValue_FallsBackToPage1` (Theory: abc, 0, -2, page=, 99999999999999)
- `SyncPageToUrl` push para cambio de página del usuario → `UserPageChange_PushesHistoryEntry_WithPageParam`
- `SyncPageToUrl` replace para reset programático (categoría / búsqueda) → `ProgrammaticReset_CategoryFilter_RemovesPageParam_WithReplaceSemantics`, `SearchInput_OnPage2_RemovesPageParam_ViaReplace` (FakeTimeProvider congela el debounce)
- Preservación de otros query params y fragmento → `UserPageChange_PreservesOtherQueryParams_AndFragment`
- `HandleLocationChanged` back/forward restauran página → `LocationChanged_ToDifferentPage_LoadsThatPage_Once`
- Navegación propia no dispara doble carga → `OwnNavigation_FromUserPageChange_DoesNotDoubleLoad`
- Clamp post-carga `page > TotalPages` sin loop, con URL replace → `DeepLink_BeyondLastPage_ClampsToLastPage_WithoutLoop`

Cobertura preexistente (no duplicada): clampa/staleness de pager y LocationChanged superseding en `StorefrontPaginationTest`; limpieza de params de retorno de pago (conserva `?page=2`) en `StorefrontPaymentReturnTest`; deep link `?page=2` + branding en `StorefrontPageTest.DeepLinkWithPageParam_RendersBranding_AndFetchesStoreOnce`.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #152: 13 tests en archivo NUEVO (sin tocar el test flaky DebouncedSearch según coordinación) cubriendo cada escenario del body — deep link ?page=3, inválidos→página 1 (5 casos), push de historia en cambio de usuario vs replace en resets programáticos, preservación de otros params + fragment, back/forward una carga, sin doble carga, clamp beyond-last-page sin loop con replace. Tabla escenario→cobertura en el ítem; no duplica tests existentes. 988 verdes.
