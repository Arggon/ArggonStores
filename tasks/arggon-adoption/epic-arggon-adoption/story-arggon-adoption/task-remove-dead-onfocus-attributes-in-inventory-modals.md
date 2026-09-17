---
type: task
status: in_progress
id: task-remove-dead-onfocus-attributes-in-inventory-modals
title: Remove dead onfocus attributes in inventory modals
assignee: Arggon
branch: feat/task-remove-dead-onfocus-attributes-in-inventory-modals
parent: story-arggon-adoption
labels: [blazor, cleanup]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T02:53:37.098Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-remove-dead-onfocus-attributes-in-inventory-modals
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-remove-dead-onfocus-attributes-in-inventory-modals.md
  Leaves live only under a story. id is the filename stem: task-remove-dead-onfocus-attributes-in-inventory-modals.
  CLI `arggon create task remove-dead-onfocus-attributes-in-inventory-modals` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Remove dead onfocus attributes in inventory modals

## Context

Los tres modales de inventario llevaban el atributo literal `onfocus="this.select()"` sobre `<input>`/`<textarea>` crudos. El atributo SÍ se renderiza al DOM y ejecuta como JS inline, pero la CSP de producción (`script-src 'self'` sin `'unsafe-inline'` en `wwwroot/staticwebapp.config.json`) lo bloquea; en dev (sin cabecera CSP) sí funcionaba. Se portó el comportamiento a JS interop real para conservar el UX de selección al enfocar en el POS.

## Acceptance

- [x] Literal `onfocus="this.select()"` eliminado de InventoryStockModal, InventoryPriceModal e InventoryDescriptionModal.
- [x] Select-on-focus portado al modo Blazor: `FocusAsync` + `Helpers/InputSelectInterop.cs` (`FocusAndSelectAsync`) + `wwwroot/js/inputSelect.js` (módulo ES, import dinámico), llamado desde `OnAfterRenderAsync` existente.
- [x] Tests bUnit nuevos: cada modal renderiza SIN el atributo literal (`DoesNotContain("onfocus=")`); suite completa 1001/1001 verde.
- [x] `dotnet build` raíz verde.
- [x] Sweep repo-wide: único otro literal `on*` inline restante es `UnitProductModal.razor:28` (fuera de alcance de este ítem; reportado al coordinador).

## Notes

### 2026-09-17 @Arggon
Origen: reviews de PR #114 y #132. InventoryDescriptionModal.razor usa onfocus="this.select()" literal (no-op en Blazor WASM sin JS interop) e InventoryStockModal/InventoryPriceModal tienen el mismo patrón inline sobre input DOM crudo — misma clase de vector que el hardening de splatting (#299/#114). Decidir: eliminar el atributo muerto o portarlo a FocusAsync/JS interop real si la selección al focus aporta.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #157: la premisa muerta era incorrecta — el atributo SÍ renderiza y ejecuta JS inline en dev, pero el CSP de producción (script-src self sin unsafe-inline) lo bloquea silenciosamente desde #125. Decisión correcta: PORTAR (select-on-focus es UX real del cajero) vía InputSelectInterop + inputSelect.js (módulo ES dinámico, sin implicaciones CSP). Sweep limpio salvo UnitProductModal.razor:28 (follow-up archivado). 1001/1001.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #157: la premisa muerta era incorrecta - el atributo SI renderiza y ejecuta JS inline en dev, pero el CSP de produccion (script-src self sin unsafe-inline) lo bloquea silenciosamente desde #125. Decision correcta: PORTAR (select-on-focus es UX real del cajero) via InputSelectInterop + inputSelect.js (modulo ES dinamico, sin implicaciones CSP). Sweep limpio salvo UnitProductModal.razor:28 (follow-up archivado). 1001/1001.
