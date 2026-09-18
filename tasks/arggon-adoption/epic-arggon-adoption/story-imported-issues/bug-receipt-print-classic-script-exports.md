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

`wwwroot/js/receipt-print.js` declara exports ESM (líneas 95, 175, 199, 241: buildReceiptCommands/discoverPrinter/printReceipt/isWebUsbSupported) pero `wwwroot/index.html:42` lo cargaba como script clásico (sin `type="module"`) → `SyntaxError: Unexpected token 'export'` al parsear en TODAS las páginas; el archivo nunca cargaba y la impresión térmica de recibos POS quedó rota desde 86393679. Repro: cualquier página del POS con window.onerror muestra el SyntaxError; el botón de impresión térmica falla porque el módulo referenciado por `import('./js/receipt-print.js')` nunca llegó a parsear. Introducido por 86393679 (feat: receipt printing service); detectado en el smoke Playwright de task-issue-4 (PR #438).

## Acceptance

- [x] El tag de `js/receipt-print.js` en `index.html` usa `type="module"` (archivo verificado como ES module válido: import de Node → exports buildReceiptCommands/discoverPrinter/printReceipt/isWebUsbSupported).
- [x] Sin SyntaxError al cargar: el script ya no se parsea como clásico; CSP `script-src 'self'` permite módulos same-origin (mismo mecanismo ya usado por date-time.js).
- [x] Impresión de recibos funcional: `ReceiptPrintService` consume el módulo vía dynamic `import()` (patrón establecido del repo, sin cambios C#) y sus identifiers (`isWebUsbSupported`, `discoverPrinter`, `printReceipt`) están cubiertos por `ReceiptPrintServiceTest`.
- [x] Test de regresión `IndexHtmlScriptTagsTest` (2/2): (a) todo `js/*.js` listado estáticamente en index.html con exports top-level debe tener `type="module"`; (b) assertion focalizada sobre receipt-print.js.
- [x] Suite Web completa verde: 1360/1360 (`dotnet test tests/ArggonStores.Web.Tests`).

## Notes

### 2026-09-18 @Arggon
Hallazgo del smoke Playwright de task-issue-4 (PR #438, fuera de alcance de ese ítem): wwwroot/js/receipt-print.js declara exports (líneas 95, 175, 199, 241: buildReceiptCommands/discoverPrinter/printReceipt/isWebUsbSupported) pero index.html:42 lo carga como script clásico sin type='module' → SyntaxError: Unexpected token 'export' en TODAS las páginas (verificado con window.onerror desde login); el módulo nunca carga y la impresión de recibos está rota. Introducido por commit 86393679 (feat: receipt printing service). Fix sugerido: type='module' en el tag + import dinámico desde los callers, o quitar los exports. Evidencia adicional en el PR #438 y reporte del smoke (/tmp/smoke-task-issue-4/).

### 2026-09-18 @Arggon
Investigación (arranque desde cero tras cortes eléctricos, worktree limpio): (1) Patrón del repo para interop JS: TODOS los módulos de wwwroot/js usan export ESM y se consumen desde C# via InvokeAsync<IJSObjectReference>("import", "./js/<file>.js") — BarcodeScanService→barcode.js, BroadcastChannelService→broadcastChannel.js, KeyboardShortcutService→keyboard.js, ReceiptPrintService→receipt-print.js, LocalStorage/Storefront→storage.js, Receipt.razor→receipt-pdf.js, ModalSheet→modalDialog.js, DateTimeZoneService→date-time.js. (2) ReceiptPrintService.cs:32 YA hace dynamic import correcto e invoca isWebUsbSupported/discoverPrinter/printReceipt — no requiere cambios C#. (3) index.html estática: scrollHeader.js y mercadopago.js son clásicos legítimos (exponen window.*, sin export); date-time.js ya se lista con type='module' — precedente establecido para módulos estáticos. (4) CSP (staticwebapp.config.json) script-src 'self' permite módulos same-origin. (5) Tests existentes: ReceiptPrintServiceTest ya cubre identifiers interop + payload. DECISIÓN DE FIX: agregar type='module' al tag de receipt-print.js en index.html:42 — cambio mínimo (1 atributo), consistente con el precedente date-time.js, mantiene el warm-up/validación del módulo al cargar la página y la misma instancia de módulo para el import dinámico de C# (misma URL resuelta /js/receipt-print.js). Descartados: bridge window.* ( contradice el patrón ESM establecido) y wrapper con dynamic import (capa extra innecesaria). Siguiente: fix + test de regresión estilo StaticWebAppConfigTests (assert determinista: todo js/*.js listado en index.html que use export debe tener type='module').

### 2026-09-18 @Arggon
FIX IMPLEMENTADO (commit 709adee9): type="module" en el tag de js/receipt-print.js en wwwroot/index.html:42. Por qué: el patrón establecido del repo es módulos ESM consumidos desde C# via dynamic import() (ReceiptPrintService.cs:32 ya lo hacía bien, no hubo cambios C#); date-time.js fija el precedente de módulos estáticos con type='module'; cambio mínimo de 1 atributo; CSP script-src 'self' ya lo permite; el tag estático pre-parsea/valida y comparte instancia con el import dinámico (misma URL). Verificación: (1) node import del archivo → parsea OK, exporta buildReceiptCommands/discoverPrinter/printReceipt/isWebUsbSupported; (2) test de regresión nuevo IndexHtmlScriptTagsTest (estilo StaticWebAppConfigTests): todo js/*.js listado en index.html con export top-level debe tener type='module' + assertion focalizada receipt-print.js — 2/2 pasa; (3) suite Web completa: 1360/1360 en 4s; (4) dotnet build solución: 0 errores; (5) arggon validate: ok. Acceptance tickeada en el md. Cambios: index.html (1 atributo), tests/ArggonStores.Web.Tests/IndexHtmlScriptTagsTest.cs (nuevo, 101 líneas). Desvíos: ninguno. Pendiente: PR a dev, review del coordinador.

### 2026-09-18 @Arggon
Review verdict (coordinator): APPROVED. PR #439 — fix mínimo y consistente (type=module con el precedente date-time.js; ReceiptPrintService ya hacía el dynamic import correcto, sin cambios C#); test de regresión IndexHtmlScriptTagsTest generaliza el guard a todo js/*.js estático con exports; suite 1360/1360. Mergeado en dev.
