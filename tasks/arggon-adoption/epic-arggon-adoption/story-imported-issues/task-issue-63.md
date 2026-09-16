---
type: task
status: in_progress
id: task-issue-63
title: "issue #63: MyProfile: labels visibles faltantes en formulario de dirección (mismo defecto que #277)"
assignee: Arggon
branch: feat/task-issue-63
parent: story-imported-issues
labels: [enhancement, blazor, ux, priority-medium]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T22:16:10.350Z"
issue: 63
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-63
---
### Problema
`src/blazor/ArggonStores.Web/Pages/Account/MyProfile.razor` (~líneas 142–150) tiene inputs de dirección placeholder-only, sin `<label>` ni `aria-label` — el mismo defecto corregido en el checkout por #277 / PR #336.

### Solución propuesta
Aplicar el mismo patrón de `<label>`-wrapper visible usado en `Storefront.razor` (ver PR #336) y considerar `fieldset`/`legend`.

### Verificación
- axe scan o revisión manual sin violaciones de `label`.
- Agregar cobertura axe si el change de #336 dejó infraestructura reutilizable (Deque.AxeCore.Playwright ya está en Directory.Packages.props).

### Acceptance
- [x] Los 6 inputs del formulario de dirección (`address-label`, `address-line1`, `address-line2`, `address-city`, `address-state`, `address-postal`) están envueltos en `<label>` visible (patrón label-wrapper de StorefrontCheckout.razor / PR #336), conservando los placeholders como hint.
- [x] El grupo de dirección usa `<fieldset>` con `<legend>` (sr-only; el título visible sigue siendo el `h3` para no duplicar texto).
- [x] Sin cambios en la lógica de carga/guardado de la página (solo markup).
- [x] Cobertura bUnit: `Profile_AddressForm_EveryInputHasVisibleLabel` en `tests/ArggonStores.Web.Tests/Pages/AccountPagesTest.cs` (label visible por input + fieldset/legend).
- [x] No se agregó scan axe Playwright: la página requiere sesión de cliente autenticada y no existe infra E2E de registro/login de cliente — se prefirieron aserciones bUnit (lo permitido por el ítem).
- [x] `dotnet build` OK; `dotnet test tests/ArggonStores.Web.Tests` 846/846 passed.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #63

### 2026-09-16 @Arggon
Review verdict (coordinator): APPROVED. PR #115: 6 inputs placeholder-only del formulario de dirección ahora con label-wrapper visible (patrón PR #336) + fieldset con legend sr-only (h3 visible retenido). Test bUnit de asociación label-input. Ruta axe E2E descartada con justificación (MyProfile tras CustomerAuthGate sin infra de login customer en E2E). 846/846.
