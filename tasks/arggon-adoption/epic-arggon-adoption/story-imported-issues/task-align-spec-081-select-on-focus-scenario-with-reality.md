---
type: task
status: in_progress
id: task-align-spec-081-select-on-focus-scenario-with-reality
title: Align spec-081 select-on-focus scenario with reality
assignee: Arggon
branch: feat/task-align-spec-081-select-on-focus-scenario-with-reality
parent: story-imported-issues
labels: [documentation]
created: "2026-09-17"
updated: "2026-09-19"
claimed_at: "2026-09-19T16:25:20.803Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-align-spec-081-select-on-focus-scenario-with-reality
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-align-spec-081-select-on-focus-scenario-with-reality.md
  Leaves live only under a story. id is the filename stem: task-align-spec-081-select-on-focus-scenario-with-reality.
  CLI `arggon create task align-spec-081-select-on-focus-scenario-with-reality` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Align spec-081 select-on-focus scenario with reality

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] Decisión tomada e implementada: (a) select-on-focus implementado — el input de cantidad del modal de unidad re-selecciona su valor en cada focus (click/tab), no solo al abrir. Spec `spec-pos-stock-validation-081` queda sin cambios (describe el comportamiento correcto); la realidad se alineó al spec. Cubierto por tests bUnit (modal + stepper) y suite Web completa verde.

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #219 (task-migrate-unitproductmodal). spec-pos-stock-validation-081 promete select-on-click/tab-focus del input de cantidad, pero la implementacion solo focus+select al abrir el modal (desde #167). Decidir: implementar el listener de select-on-focus o estrechar el escenario del spec a 'al abrir el modal'.

### 2026-09-19 @Arggon
Decision: (a) implementar select-on-focus (no estrechar el spec). Fundamento: (1) el comportamiento original (5ed5a4d2) era onfocus="this.select()" en TODO focus; el fix CSP (237dd905) lo dejo solo en focus-al-abrir como efecto colateral de la migracion a interop — el spec describe la intencion original, la implementacion era la regresion. (2) UX POS: tras tocar +/- del stepper el focus sale del input; al volver (click/tab) re-seleccionar permite sobreescribir con un digito en vez de editar/concatenar — mismo patron rapido que al abrir. (3) Costo minimo: @onfocus nativo de Blazor + SelectTextAsync reutilizando el modulo inputSelect.js ya existente (CSP-safe, sin handlers inline). Implementacion: QuantityStepper gana parametro opt-in SelectOnFocus (default false — el spec lo exige solo para el modal de unidad; los modales de peso no cambian), UnitProductModal lo activa. Tests bUnit: focus del input invoca selectText (modal y stepper), default sin interop, y el guard CSP se refino a prohibir el atributo literal onfocus (blazor:onfocus de Blazor es cableado de eventos, no script inline). Suite Web completa verde (1387/1387). Spec spec-pos-stock-validation-081 sin cambios. PR a dev referencia este item.

### 2026-09-19 @Arggon
Review verdict (coordinator): APPROVED. PR #464 — decision (a) correcta con arqueologia (el select-on-focus era el comportamiento original; el fix CSP lo estrecho como efecto colateral — la implementacion era la regresion, no la spec); wiring @onfocus de Blazor (evento delegado, CSP-safe) + interop inputSelect.js reutilizado; opt-in (default off) bien acotado al modal de unidad; guard CSP refinado distinguiendo atributo literal (bloqueado) del cableado blazor:onfocus; suite 1387/1387 con 3 tests de contrato nuevos. SMOKE: intentado (stack desde el worktree, login OK, #pos-cart OK) pero el click de producto del catalogo POS no fue alcanzable dentro del presupuesto de intentos — aceptado sobre base bUnit+interop: el input del stepper es type=text (select() universalmente soportado) y el mismo interop esta productivo en el path open-modal. Riesgo residual: opt-in en un solo modal. Mergeado en dev.
