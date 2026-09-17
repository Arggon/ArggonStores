---
type: task
status: in_progress
id: task-fix-unitproductmodal-onfocus-csp-blocked-handler
title: Fix UnitProductModal onfocus CSP-blocked handler
assignee: Arggon
branch: feat/task-fix-unitproductmodal-onfocus-csp-blocked-handler
parent: story-arggon-adoption
labels: [blazor]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T07:47:03.119Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-fix-unitproductmodal-onfocus-csp-blocked-handler
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-fix-unitproductmodal-onfocus-csp-blocked-handler.md
  Leaves live only under a story. id is the filename stem: task-fix-unitproductmodal-onfocus-csp-blocked-handler.
  CLI `arggon create task fix-unitproductmodal-onfocus-csp-blocked-handler` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Fix UnitProductModal onfocus CSP-blocked handler

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] Literal `onfocus="this.select()"` removed from UnitProductModal.razor quantity input.
- [x] Select-on-focus wired via `InputSelectInterop.FocusAndSelectAsync` (dynamic `./js/inputSelect.js` import) from the existing `OnAfterRenderAsync`/`shouldFocus` flow — same shape as the inventory modals (PR #157); no new JS.
- [x] bUnit tests: markup contains no literal `onfocus=`, and the focus flow invokes the interop (`import ./js/inputSelect.js` + `selectText`), JSInterop Loose mode per precedent.
- [x] Swept src/blazor for other literal inline handlers — none remain.
- [x] `dotnet build` green; UnitProductModalTest + Inventory*ModalTest suites green (24/24).

## Notes

### 2026-09-17 @Arggon
Origen: sweep de PR #157 (task-remove-dead-onfocus). UnitProductModal.razor:28 conserva onfocus= this.select() literal - vivo en dev, bloqueado por CSP en produccion (mismo hallazgo que los modals de inventario). Mismo fix: InputSelectInterop + inputSelect.js, o remover si el select-on-focus no aporta ahi.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #167: trabajo parcial de la sesion interrumpida verificado y completado - literal onfocus removido, select-on-focus via InputSelectInterop + inputSelect.js (precedente #157), sweep limpio (era el ultimo handler inline del repo). Tests nuevos: markup sin atributo + asercion de interop real (import + selectText) - patron mas fuerte que el de #157 para futuros fixes CSP. 24/24 en subset.
