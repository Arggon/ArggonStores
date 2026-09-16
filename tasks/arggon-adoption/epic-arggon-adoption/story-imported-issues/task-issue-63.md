---
type: task
status: todo
id: task-issue-63
title: "issue #63: MyProfile: labels visibles faltantes en formulario de dirección (mismo defecto que #277)"
parent: story-imported-issues
labels: [enhancement, blazor, ux, priority-medium]
created: "2026-09-16"
updated: "2026-09-16"
issue: 63
---
### Problema
`src/blazor/ArggonStores.Web/Pages/Account/MyProfile.razor` (~líneas 142–150) tiene inputs de dirección placeholder-only, sin `<label>` ni `aria-label` — el mismo defecto corregido en el checkout por #277 / PR #336.

### Solución propuesta
Aplicar el mismo patrón de `<label>`-wrapper visible usado en `Storefront.razor` (ver PR #336) y considerar `fieldset`/`legend`.

### Verificación
- axe scan o revisión manual sin violaciones de `label`.
- Agregar cobertura axe si el change de #336 dejó infraestructura reutilizable (Deque.AxeCore.Playwright ya está en Directory.Packages.props).

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #63
