---
type: task
status: in_progress
id: task-inventory-form-missing-stock-input-and-dead-modals
title: "Inventory form: missing Stock input and dead modals"
assignee: Arggon
branch: feat/task-inventory-form-missing-stock-input-and-dead-modals
parent: story-arggon-adoption
labels: []
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T23:59:58.356Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-inventory-form-missing-stock-input-and-dead-modals
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-inventory-form-missing-stock-input-and-dead-modals.md
  Leaves live only under a story. id is the filename stem: task-inventory-form-missing-stock-input-and-dead-modals.
  CLI `arggon create task inventory-form-missing-stock-input-and-dead-modals` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Inventory form: missing Stock input and dead modals

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] ProductFormModal (edit mode) muestra input de Stock precargado; al guardar, un stock cambiado persiste vía `UpdateInventoryAsync` preservando MinStock; no se renderiza en modo Add.
- [x] Botón rojo "Eliminar Producto" en modo Editar que abre `InventoryDeleteConfirmation` (antes muerto); cancelar mantiene el form abierto; confirmar elimina y cierra ambos.
- [x] `InventoryDescriptionModal` ya no es camino muerto: se abre desde el campo compacto Descripción dentro de `ProductFormModal` (Guardar aplica texto recortado; Cancelar descarta).
- [x] Página Inventory sin referencias muertas (estado/handlers de descripción eliminados del code-behind).
- [x] Spec `spec-inventory-table-mobile-058` alineada (notas de gap → implementado).
- [x] bUnit tests nuevos (ProductFormModalTest, 7 tests); suite Web.Tests completa verde (926).

## Notes

### 2026-09-16 @Arggon
Origen: ola W09 (PR #97). `spec-inventory-table-mobile-058` documenta gaps verificados: `ProductFormModal` no tiene input de Stock ni botón Eliminar; `InventoryDescriptionModal` e `InventoryDeleteConfirmation` son caminos muertos (inalcanzables). Decidir producto: completar el form/modales o retirarlos, y alinear la spec.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #132: diagnóstico verificado contra spec-inventory-table-mobile-058 (tres gaps reales). Stock input en edit mode (con guard StoreId como el de precio, MinStock preservado vía UpdateInventoryAsync, no llama si no cambió), flujo de borrado revivido vía OnDelete → confirmación existente, descripción como campo compacto que abre el InventoryDescriptionModal existente (sub-modal, Escape cierra primero). 7 tests bUnit; 926/926. Sin gap de API (no hizo falta endpoint nuevo).
