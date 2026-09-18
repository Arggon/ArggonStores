---
type: bug
status: in_progress
id: bug-receipt-print-classic-script-exports
title: "receipt-print.js: exports en script clásico rompen impresión de recibos"
assignee: Arggon
branch: fix/bug-receipt-print-classic-script-exports
parent: story-imported-issues
labels: [bug, blazor, reliability]
created: "2026-09-18"
updated: "2026-09-18"
claimed_at: "2026-09-18T17:22:00.833Z"
worktree_path: /home/arggon/Projects/ArggonStores-bug-receipt-print-classic-script-exports
---


<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/bug-receipt-print-classic-script-exports.md
  Leaves live only under a story. id is the filename stem: bug-receipt-print-classic-script-exports.
  CLI `arggon create bug receipt-print-classic-script-exports` adds the bug- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# receipt-print.js: exports en script clásico rompen impresión de recibos

## Context

<!-- What went wrong / how to reproduce. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-18 @Arggon
Hallazgo del smoke Playwright de task-issue-4 (PR #438, fuera de alcance de ese ítem): wwwroot/js/receipt-print.js declara exports (líneas 95, 175, 199, 241: buildReceiptCommands/discoverPrinter/printReceipt/isWebUsbSupported) pero index.html:42 lo carga como script clásico sin type='module' → SyntaxError: Unexpected token 'export' en TODAS las páginas (verificado con window.onerror desde login); el módulo nunca carga y la impresión de recibos está rota. Introducido por commit 86393679 (feat: receipt printing service). Fix sugerido: type='module' en el tag + import dinámico desde los callers, o quitar los exports. Evidencia adicional en el PR #438 y reporte del smoke (/tmp/smoke-task-issue-4/).
