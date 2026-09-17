---
type: bug
status: in_progress
id: bug-storefront-crash-on-weight-entry-and-checkout
title: Storefront crash on weight entry and checkout
assignee: Arggon
branch: fix/bug-storefront-crash-on-weight-entry-and-checkout
parent: story-imported-issues
labels: [blazor, bug]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T19:51:08.822Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-bug-storefront-crash-on-weight-entry-and-checkout
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/bug-storefront-crash-on-weight-entry-and-checkout.md
  Leaves live only under a story. id is the filename stem: bug-storefront-crash-on-weight-entry-and-checkout.
  CLI `arggon create bug storefront-crash-on-weight-entry-and-checkout` adds the bug- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Storefront crash on weight entry and checkout

## Context

<!-- What went wrong / how to reproduce. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: smoke E2E delegado de la ronda de decisiones (PRs #200/#202/#203). BLOQUEANTE repro 5/5: comentarios Razor colocados DENTRO de la lista de atributos de QuantityStepper se compilan como atributos DOM literales - el browser lanza InvalidCharacterError en setAttribute y TUMBA el renderer. 2 sitios introducidos por #203: StorefrontWeightModal.razor:35-37 y StorefrontCartLines.razor:19-25 (esta ultima incondicional para TODA linea del carrito, unit incluida) - rompe la entrada de peso del storefront y TODO el guest checkout (Confirmar Pedido sin network call, renderer muerto). bUnit no lo ve (tolera atributos invalidos; el DOM real no). Ademas: (a) SweepStaleOrderTokensAsync (Storefront.razor.cs:185) llama InvokeAsync int pero storage.js devuelve string[] - JsonException no capturada en cada carga del storefront; (b) ShiftReportModal ignora Esc y backdrop (solo el boton Cerrar) - verificar si intencional. Evidencia: /tmp/smoke-fin2-*.png; consola crit WebAssemblyRenderer[100].

### 2026-09-17 @Arggon
Verificacion E2E post-fix (smoke delegado re-run, PASS 6/6) sobre dev con PR #204: (1) stepper del modal de peso renderiza y 1.37 kg se agrega (cart line 1.37 kg, $1.91); (2) lineas unit y weight renderizan sin barra de crash; (3) REGRESION CLAVE: guest checkout vuelve a funcionar (POST orders 201 + confirmacion Pedido Creado); (4) sin atributos @* en markup; (5) JsonException del sweep desaparecida (0 crit en 3 cargas); (6) Esc de ShiftReportModal cierra con foco en body y backdrop click tambien (el dialogo era casi full-width: primer clic del agente cayo en el panel). Evidencia: /tmp/smoke-fin3-*.png. Cosmetico archivado: cantidad unitaria renderiza 1.0 (formato 2-decimales en linea unitaria).
