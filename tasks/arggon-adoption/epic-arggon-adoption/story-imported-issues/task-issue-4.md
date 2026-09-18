---
type: task
status: in_progress
id: task-issue-4
title: "issue #4: UI: migrar pagers restantes (CashShifts, CashReconciliation, SalesHistory, Orders) a PagerNav"
assignee: Arggon
branch: feat/task-issue-4
parent: story-imported-issues
labels: [enhancement, blazor]
created: "2026-09-16"
updated: "2026-09-18"
claimed_at: "2026-09-18T14:57:23.939Z"
issue: 4
worktree_path: /home/arggon/Projects/ArggonStores-task-issue-4
---
Follow-up de #308 (PR #427). El audit del issue #308 encontró **10 instancias del pager en 7 archivos**; el PR #427 migró solo las 3 del alcance original (Storefront, Inventory, StoreSearch) al componente compartido `PagerNav` (`Components/UI/`). Quedan **7 instancias en 4 páginas**, todas agregadas/estabilizadas en los merges de mobile card lists (13-14/09):

- `Pages/CashShifts.razor:115-137` (desktop) y `:201-212` (mobile)
- `Pages/CashReconciliation.razor:113-135` (desktop) y `:203-214` (mobile)
- `Pages/SalesHistory.razor:170-181` (desktop) y `:216-227` (mobile)
- `Pages/Orders.razor:123-134`

## Qué necesita el componente para cubrirlas ( gaps de API detectados en el audit + code review #427)

1. **Contador de rango**: las variantes desktop de CashShifts/CashReconciliation muestran "Mostrando N - M de T" (rango de filas + total). Requiere params opcionales (`TotalCount`/`PageSize`, o un `RenderFragment` de counter) o un modo de indicador alternativo.
2. **Migración de callbacks**: estas páginas usan `PreviousPage()`/`NextPage()` **sin parámetro**. Opciones: traductor `page => page < current ? PreviousPage() : NextPage()` en el call site, o migrar handlers a firma `(int)` (preferida, design D3 de #427).
3. **Layouts extra**: SalesHistory/Orders usan pagers en toolbars alineados; evaluar promover la justificación a parámetro (hoy `Inventory` overridea el base centrado con `justify-between!`, primer `!important` del repo) o sacar `justify-center` del base.
4. **Herencia del contrato "busy no gatea"**: en `PagerNav`, disabled-por-busy es affordance visual/a11y; el gating del request lo posee el host (los hosts clampéan y el storefront descarta stale responses). Los hosts que adopcien deben garantizar su propio gating o duplicarán requests.
5. **a11y residual**: agregar `aria-hidden="true"` a los `<span class="material-symbols-outlined">chevron_*</span>` de `PagerNav.razor` (hoy contaminan el accessible name: "chevron_left Anterior"). Sin regresión de tests (verificado en review #427).
6. **Wiring de carga**: aprovechar para dotar de flag de carga a Inventory (hoy `IsBusy` queda en `false` por diseño "no inventar estado") y revisar la carrera de respuestas preexistente en `Inventory.razor.cs:127-146` (sin request-id/cancelación; patrón de referencia: `Storefront.razor.cs`).

## Criterios de aceptación

- [x] Las 4 páginas renderizan el pager exclusivamente vía `PagerNav` (grep "Mostrando página" en `Pages/` sin matches).
- [x] El componente soporta contador simple y de rango sin breaking changes para los 3 hosts existentes.
- [x] `StorefrontPaginationTest`/`StorefrontNotFoundStateTest` siguen intactos; cada página migrada gana assertions mínimas de pager (region present/absent, bounds, busy).
- [x] `dotnet build`, `dotnet test tests/ArggonStores.Web.Tests` (818+), `dotnet format --verify-no-changes`, y smoke Playwright de las 4 pantallas (desktop + mobile).

Referencias: #308, PR #427, spec `shared-pager-navigation`, `openspec/changes/archive/2026-09-15-add-shared-pagernav-component/` (design Riesgos/Trade-offs).

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #4

### 2026-09-16 @Arggon
Evidencia de la ola W09 (PR #97): SalesHistory sigue con paginación inline (Anterior/Siguiente) en vez de `PagerNav` — `spec-sales-history-mobile-093` quedó con cross-reference a `spec-shared-pager-navigation-102` y nota de gap. Este item cubre esa migración.

### 2026-09-18 @Arggon
Migración completada (PR feat/task-issue-4 -> dev). Veredicto: los 7 pagers inline de las 4 páginas ahora renderizan exclusivamente vía PagerNav; grep "Mostrando página" en Pages/ sin matches.

Cambios: PagerNav gana TotalCount/PageSize opcionales (contador de rango "Mostrando N - M de T" con clamp en la última página parcial), param Justify (center default/between/start/end) que reemplaza el único justify-between! del repo, y aria-hidden en los chevrons. Handlers migrados a firma PageChanged(int) (design D3). Cada host posee su gating con flag isBusy (contrato busy-no-gatea). Inventory: flag de carga + guard de stale responses por request-id + cancelación linked a disposeCts (patrón Storefront.razor.cs); OCE ya no surfacea como toast de error.

Gates: dotnet build OK (0 errores); dotnet test tests/ArggonStores.Web.Tests 1354/1354 (incluye StorefrontPaginationTest/StorefrontNotFoundStateTest intactos y ~24 tests nuevos: contador rango/simple, clamp, Justify matrix, chevron a11y, region present/absent por data-testid, bounds, aria-busy en vuelo, doble-click gateado, stale-response descartado); dotnet format --verify-no-changes exit 0; arggon validate ok.

Smoke Playwright (stack del worktree, admin/admin123, datos demo 45 turnos/35 ventas/35 pedidos): 4 pantallas x desktop(1280)+mobile(390), 58/58 checks — pager renderiza, contadores correctos (rango "Mostrando 1 - 20 de 45" en desktop Caja/Conciliación, "página 1 de 3/4" en el resto), Anterior disabled en página 1, Siguiente/Anterior navegan y actualizan contador, aria-busy false en reposo, sin errores de consola atribuibles. Screenshots: /tmp/smoke-task-issue-4/ (8 png).

Finding preexistente (fuera de alcance, reportado): wwwroot/js/receipt-print.js contiene statements export pero se carga como classic script en index.html -> SyntaxError "Unexpected token 'export'" en TODAS las páginas (verificado con window.onerror probe desde la pantalla de login, archivo intacto en esta branch; commit 86393679). Sugerencia: type="module" o quitar el export.

Specs: spec-shared-pager-navigation-102 actualizada (contador de rango, Justify, chevron a11y, escenario de doble-click); gap note de spec-sales-history-mobile-093 marcada resuelta. Criterios de aceptación tickeados en el md del ítem.

### 2026-09-18 @Arggon
Review verdict (coordinator): APPROVED. PR #438 — PagerNav con API aditiva (TotalCount/PageSize nullable → fallback al contador simple, sin breaking para los 3 hosts; Justify con el idiom string-param de Button; clamp correcto en página parcial final; chevrons aria-hidden); 7 pagers inline eliminados en 4 páginas (grep 'Mostrando página' en Pages/ = 0); Inventory con port fiel del patrón Storefront (CTS linked + request-id con guard en ambos awaits, finally condicionado al request vigente, OCE sin toast, dispose con higiene) y eliminado el único justify-between! del repo; specs actualizadas. Gates: build 0 errores, suite 1354/1354, format --verify-no-changes ok, smoke Playwright 58/58 en 4 pantallas x desktop/mobile con 8 screenshots. Hallazgo preexistente fileado: bug-receipt-print-classic-script-exports. Mergeado en dev. Issue GH #428 cerrado.
