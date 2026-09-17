---
type: task
status: in_progress
id: task-pos-shift-modals-decide-mobile-sheet-vs-centered-dialog
title: "POS shift modals: decide mobile sheet vs centered dialog"
assignee: Arggon
branch: feat/task-pos-shift-modals-decide-mobile-sheet-vs-centered-dialog
parent: story-arggon-adoption
labels: [ux]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T18:18:18.235Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-pos-shift-modals-decide-mobile-sheet-vs-centered-dialog
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-pos-shift-modals-decide-mobile-sheet-vs-centered-dialog.md
  Leaves live only under a story. id is the filename stem: task-pos-shift-modals-decide-mobile-sheet-vs-centered-dialog.
  CLI `arggon create task pos-shift-modals-decide-mobile-sheet-vs-centered-dialog` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# POS shift modals: decide mobile sheet vs centered dialog

## Context

The POS runs on phones, but every shift modal rendered a single centered-dialog markup with no mobile adaptation. The coordinator recorded the product decision in Notes (2026-09-17): bottom sheet on mobile, centered dialog on tablet/desktop, desktop unchanged. The "shift modals" turned out to be the four modal surfaces around cash shifts — `OpenShiftModal`, `CashMovementModal`, `AdjustShiftModal` and `ShiftReportModal`; `CloseShiftScreen` is a full-screen takeover (not a centered modal) and has no confirm modals inside it, so it is intentionally left as is.

## Acceptance

- [x] `Components/UI/ModalSheet.razor` primitive: one markup tree that renders a bottom sheet below `md` (full-bleed width, top-rounded, `animate-sheet-in` slide-up, safe-area bottom padding) and a centered dialog at `md+` (unchanged desktop look: `max-w-lg`/`max-w-2xl`, `rounded-2xl`, `p-6 md:p-8`, `animate-modal-in`).
- [x] Dialog semantics per the ARIA APG dialog pattern (task-issue-80 list): `role="dialog"`, `aria-modal="true"`, `aria-labelledby` title, Esc to close, backdrop click + labeled close button, minimal focus trap (Tab cycling) and background scroll lock via `wwwroot/js/modalDialog.js`.
- [x] Shift modals migrated (presentation only, logic untouched): `OpenShiftModal`, `CashMovementModal` (POS), `AdjustShiftModal` (Cash Reconciliation), `ShiftReportModal` (Cash Shifts). Escape-to-close ownership moved from per-input handlers to the wrapper; Enter-to-submit kept on inputs.
- [x] `CloseShiftScreen` unchanged (full-screen takeover, not a centered modal; no confirm modals exist in it) — desktop stays as is.
- [x] Tailwind regenerated (`npm run build:css`) with the new `sheet-in` keyframes; DESIGN.md documents the ModalSheet pattern and the `animate-sheet-in` motion token usage.
- [x] Tests: `ModalSheetTest` (8 tests: dialog semantics, both arms of the responsive class pairs, Esc/backdrop/close-button closing, trap + scroll-lock interop activation/release, custom desktop width) and `ShiftModalsModalSheetTest` (4 tests: each migrated modal renders dialog semantics and closes via Esc / OnClose).
- [x] `dotnet build ArggonStores.slnx` green with no new warnings; `dotnet test tests/ArggonStores.Web.Tests` green (1266 passed).

## Notes

### 2026-09-17 @Arggon
DECISION (producto, via coordinator): sheet inferior en mobile (alcance de pulgar, convencion de plataforma; POS se usa en telefonos), dialogo centrado en tablet/desktop. Requiere un primitivo sheet + migrar los modals de shift. Desktop queda como esta.


### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #202: primitivo ModalSheet (una sola markup tree, dos presentaciones responsive: sheet md- / dialog centrado md+, safe-area, keyframes spring del DESIGN) + modalDialog.js con focus trap minimo (Tab cycling) y scroll lock contra-guardado; 4 modals de shift migrados (OpenShift, CashMovement, AdjustShift, ShiftReport) con ARIA APG completo (role=dialog, aria-modal, labelledby, Esc, backdrop, aria-label Cerrar); correccion del prompt: CloseShiftScreen es fullscreen sin confirm modals - el set de 4 es completo. 1266/1266 (dos corridas completas verdes). DESIGN.md documenta el patron. Smoke de flujos de shift en <768px y md+ delegado al coordinator antes de cierre de release.
