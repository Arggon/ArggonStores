---
type: task
status: in_progress
id: task-issue-22
title: "issue #22: UI: Button primitive sin cursor pointer (Tailwind v4 preflight deja <button> en cursor: default)"
assignee: Arggon
branch: feat/task-issue-22
parent: story-imported-issues
labels: [ux]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T09:04:28.829Z"
issue: 22
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-22
---
### Problema
Detectado en el smoke manual de #297 (PR #398): el primitivo `Components/UI/Button.razor` nunca definió `cursor: pointer`; Tailwind v4 preflight deja los `<button>` en `cursor: default`. Los botones primarios del design system (p.ej. "Agregar" del ProductCard) muestran flecha en desktop en vez de mano.

### Opciones
- Agregar `cursor: pointer` al `baseStyles` del primitivo (un solo punto, heredan todos los botones).
- O decidir conscientemente no hacerlo: la affordance real viene del diseño visual (hover/scale ya verificados), no del cursor (ver debate: https://uxdesign.cc/buttons-shouldnt-have-a-hand-cursor-part-2-4a6e1c8423a5).

Relacionado: #299 (endurecimiento del splat de UI/Button).

### Acceptance

- [x] `Button.razor` baseStyles carry `cursor-pointer` (option 1: single point, every Button variant inherits); disabled/loading stay `not-allowed` via the `disabled:cursor-not-allowed` variant, which wins the cascade over the base utility.
- [x] `PagerNav.razor` page buttons (Anterior/Siguiente) carry `cursor-pointer`; their pre-existing `disabled:cursor-not-allowed` is preserved.
- [x] `QuantityStepper.razor` +/− buttons carry `cursor-pointer`; pre-existing `disabled:cursor-not-allowed` preserved.
- [x] bUnit regression tests: `ButtonTest.Render_Enabled_HasCursorPointer`, `ButtonTest.Render_Disabled_KeepsCursorNotAllowedOverPointer`, `PagerNavTests.PageButtons_HaveCursorPointerWithDisabledVariantFallback`.
- [x] No CSS rebuild required: `.cursor-pointer` and `.disabled\:cursor-not-allowed` utilities already exist in the compiled `wwwroot/css/app.css` (standard Tailwind v4 utilities, used by other components).
- [x] `dotnet build` (root `ArggonStores.slnx`): 0 errors; `dotnet test tests/ArggonStores.Web.Tests`: 1051/1051 passed (3/3 new cursor tests also verified in isolation).

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #22

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #173: per-primitive segun body - Button baseStyles + disabled:cursor-not-allowed como variante (gana la cascada sobre pointer), PagerNav y QuantityStepper con disabled variantes preservadas; cursor-pointer ya estaba en el CSS compilado (sin rebuild). 3 tests nuevos. 1051/1051. Hallazgo archivado: 27 componentes + 3 layouts con botones crudos sin affordance - follow-up de sweep.
