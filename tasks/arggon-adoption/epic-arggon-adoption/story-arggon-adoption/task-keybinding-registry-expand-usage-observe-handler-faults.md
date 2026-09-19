---
type: task
status: in_progress
id: task-keybinding-registry-expand-usage-observe-handler-faults
title: "Keybinding registry: expand usage, observe handler faults"
assignee: Arggon
branch: feat/task-keybinding-registry-expand-usage-observe-handler-faults
parent: story-arggon-adoption
labels: []
created: "2026-09-16"
updated: "2026-09-19"
claimed_at: "2026-09-19T16:33:27.373Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-keybinding-registry-expand-usage-observe-handler-faults
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-keybinding-registry-expand-usage-observe-handler-faults.md
  Leaves live only under a story. id is the filename stem: task-keybinding-registry-expand-usage-observe-handler-faults.
  CLI `arggon create task keybinding-registry-expand-usage-observe-handler-faults` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Keybinding registry: expand usage, observe handler faults

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] Dispatch fault isolation: `CommandRegistry.DispatchAsync` awaits the winning handler inside a fault boundary — handler exceptions are logged at warning level, the keypress stays consumed (no cascade to lower-priority handlers, no legacy-event fallback for the same keypress), and a throwing `canExecute` is treated as not executable (spec 059 requirement + tests).
- [x] Remaining keyboard.js-forwarded keys (arrows, Delete/Backspace, Ctrl+Shift+1..9) route through the registry; legacy events fire only for unconsumed keypresses; PosLayout's async void handlers removed (spec 059 known gap closed).
- [x] Inline Escape-only handlers migrated where the registry listener is reachable: ShiftBadgePopover and CloseShiftScreen (priority 100, visibility-gated canExecute); Enter-to-confirm and input-context keys stay local, documented in spec 059.
- [x] Off-registry surfaces (ModalSheet/modalDialog.js, inventory modals, storefront/marketplace) documented as deliberate; listener-lifecycle extension beyond PosLayout flagged as follow-up candidate in the item comment.
- [x] Specs 059/060 updated in the same PR; full ArggonStores.Web.Tests suite green; `arggon validate` ok.

## Notes

### 2026-09-16 @Arggon
Origen: ola W09 (PR #97). `spec-keybinding-registry-059`: solo Escape pasa por el registry; `DispatchAsync` ejecuta handlers fire-and-forget (excepciones de handler no observadas). Evaluar migrar los demás atajos al registry y envolver el dispatch con logging/aislamiento. Relacionado: `spec-keyboard-navigation-060` (prioridades, checkout 100).

### 2026-09-19 @Arggon
Implementado en feat/task-keybinding-registry-expand-usage-observe-handler-faults (PR a dev).

(b) Aislamiento de faults: CommandRegistry.DispatchAsync ahora espera al handler ganador dentro de un boundary — excepción de handler se loguea en warning y la tecla queda consumida (sin cascada a handlers de menor prioridad, sin fallback al evento legacy en la misma pulsación); canExecute que lanza se trata como no ejecutable y se evalúa el siguiente candidato. Spec 059: requerimiento nuevo 'Dispatch observes and isolates handler faults'.

(a) Migrados al registry (ganancia real de consistencia): (1) ArrowUp/ArrowDown/Delete/Ctrl+Shift+1..9 — los [JSInvokable] del servicio despachan un KeyboardEventArgs sintético por el registry y los eventos legacy quedan solo como fallback de pulsaciones no consumidas; PosLayout registra handlers Task-returning y se eliminaron sus async void (la clase de crash-risk que motivaba los try/catch desaparece). (2) ShiftBadgePopover y CloseShiftScreen — Escape inline migrado a RegisterAsync prioridad 100 con canExecute de visibilidad; el popover antes solo cerraba con Escape si el foco estaba dentro del menú. keyboard.js intacto.

Fuera del registry (documentado en spec 059): Enter-para-confirmar (shift modals, inventory modals) y flechas del QuantityStepper por ser contexto local del input; ProductSearch porque sus flechas/Enter/Escape son un solo handler input-local cuyo Escape debe dispararse solo con foco en el buscador; ModalSheet (document-level Escape vía modalDialog.js), inventory modals y storefront/marketplace porque keyboard.js solo corre bajo PosLayout — extender el ciclo de vida del listener es candidato a follow-up (no lo fileé por alcance).

Tests: CommandRegistryTest nuevo (5), KeyboardShortcutServiceTest +7, ShiftBadgePopoverTest nuevo (3), CloseShiftScreenTest +2. Suite Web completa: 1400/1400 verde (1 flake de timing preexistente en StorefrontCartStateTest.UndoRemoveAsync en la primera corrida, verde al re-run). arggon validate ok.

### 2026-09-19 @Arggon
Review verdict (coordinator): APPROVED. PR #466 — boundary de faults bien diseñado (snapshot bajo lock con evaluacion fuera — el lock no spawnea el await, documentado; tecla consumida tras excepcion de handler evita accion a medias + duplicado; canExecute que lanza → siguiente candidato; warning-level justificado por spec-blazor-catch-block-logging-011); migracion selectiva con exclusiones razonadas en spec (input-local cohesionado no migrable a binding global); bonus: bug de reachability del Escape del popover corregido; async voids de PosLayout eliminados. 17 tests nuevos, suite 1400/1400 (1 flake preexistente del watchlist). Sin smoke de browser: cambio de routing de eventos totalmente pineable y pineado en bUnit; sin superficie visual nueva. Mergeado en dev.
