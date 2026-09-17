---
type: task
status: in_progress
id: task-issue-19
title: "issue #19: Tests: extraer registro DI duplicado de los bUnit tests de Storefront (~10 clases copian la misma lista de AddSingleton)"
assignee: Arggon
branch: feat/task-issue-19
parent: story-imported-issues
labels: [architectural-debt]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T04:58:20.192Z"
issue: 19
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-19
---
### Problema
El boilerplate de registro de servicios en el constructor de los bUnit tests de Storefront (`BunitContext.Services.AddSingleton(Mock.Of<...>)` para `IMarketplaceClientService`, `IStorefrontService`, `ICustomerSessionState`, `IAddressService`, `IToastService`, `IConfiguration`, etc.) está copiado en ~10 clases de `tests/ArggonStores.Web.Tests/Pages/Storefront*Test.cs` (incluida la nueva `StorefrontCartCheckoutButtonTest`). Cada dependencia nueva de `Storefront.razor` obliga a tocar ~10 constructores (violación DRY, alto costo de mantenimiento a medida que la página crece).

Detectado en code review del PR #404 (issue #298).

### Tareas
- [x] Agregar `StorefrontTestFixtures.RegisterStorefrontServices(BunitContext ctx, Mock<IStorefrontCartState> cartState)` (o base `StorefrontTestBase : BunitContext`) que centralice el registro de servicios. → `Common/StorefrontTestServices.RegisterStorefrontServices(this BunitContext, ...)` (extensión con defaults `Mock.Of` y parámetros opcionales por servicio, incl. `timeProvider`/`configuration`; últimas registraciones ganan, así los overrides por test siguen triviales).
- [x] Migrar las ~10 clases existentes al helper. → 17 clases migradas (la duplicación creció: PR #140 añadió `TimeProvider.System` a todas).
- [x] Extraer helper compartido para localizar el botón "Finalizar Compra" (predicado de texto duplicado en 2+ tests; ver también #338 para data-testid). → `StorefrontTestFixtures.CheckoutButton` / `ClickCheckoutButton`.

### Criterio de aceptación
- [x] Un solo lugar registra los servicios de `Storefront`; agregar una dependencia nueva a la página requiere tocar un solo archivo.
- [x] `dotnet test tests/ArggonStores.Web.Tests` verde (274/274 tests Storefront; suite completa 1007/1008 con la familia de flakes aleatorios ya conocida — el mismo falso negativo 1/1008 se reproduce sin estos cambios).

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #19

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #163: inventario real 17 clases (crecio con TimeProvider de #140); diseno correcto - extension RegisterStorefrontServices con parametros opcionales (defaults funcionales: TimeProvider.System), sin god-fixture; overrides por-test funcionan (last-registration-wins); DebouncedSearch bodies byte-identicos segun coordinacion (el conflicto con #158 se resolvio tomando el lado del helper - semanticamente equivalente); net -118 lineas; CheckoutButton fixture extraido. 1007/1008 (flake conocido).
