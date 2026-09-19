---
type: task
status: in_progress
id: task-fix-stale-05-step-comment-in-quantitystepperrazor
title: Fix stale 0.5-step comment in QuantityStepper.razor
assignee: Arggon
branch: feat/task-fix-stale-05-step-comment-in-quantitystepperrazor
parent: story-arggon-adoption
labels: []
created: "2026-09-16"
updated: "2026-09-19"
claimed_at: "2026-09-19T16:19:34.538Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-fix-stale-05-step-comment-in-quantitystepperrazor
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-fix-stale-05-step-comment-in-quantitystepperrazor.md
  Leaves live only under a story. id is the filename stem: task-fix-stale-05-step-comment-in-quantitystepperrazor.
  CLI `arggon create task fix-stale-05-step-comment-in-quantitystepperrazor` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Fix stale 0.5-step comment in QuantityStepper.razor

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] El comentario de `ButtonStep` en `QuantityStepper.razor` ya no afirma pasos 0.5-only para el storefront: documenta los valores reales por superficie — 0.1 en storefront cart lines / storefront weight modal / POS weight-entry modal (unificación storefront: PR #364) y 0.5 en la página marketplace product-detail (comportamiento vigente, cubierto por un test activo; decisión de producto registrada en e3dc92fc).
- [x] Call sites y default verificados antes de escribir: `Step` default = `CartItem.MinWeightQuantity` = 0.01 kg; `ButtonStep` 0.1m en WeightEntryModal.razor:22, StorefrontWeightModal.razor:41, StorefrontCartLines.razor:29; 0.5m en Marketplace/ProductDetail.razor:167. Sin cambios de comportamiento (diff docs-only).
- [x] `dotnet build` verde (0 errores) y 54 tests Web en verde (QuantityStepper/ProductDetail/WeightEntry/StorefrontWeight).

## Notes

### 2026-09-16 @Arggon
Origen: ola W05 (PR #93). El comentario en `QuantityStepper.razor` afirma pasos de 0.5 para líneas de peso del storefront, pero los call sites usan 0.1 en todos lados (verificado en W05, consistente con `spec-server-cart-unit-type-095`). Ajustar el comentario (o el step si la intención era 0.5 — verificar con producto).

### 2026-09-19 @Arggon
Verificación 2026-09-19 (worktree del ítem; los archivos alcanzados están idénticos a origin/dev): el comentario stale que originó el ítem ('0.1 input steps with 0.5 button steps', de 8007d6fc) ya había sido reescrito por e3dc92fc (2026-09-17, align weight quantities to two decimals) a '(0.1 or 0.5)'. Call sites actuales verificados: ButtonStep=0.1m en WeightEntryModal.razor:22, StorefrontWeightModal.razor:41 y StorefrontCartLines.razor:29 (unificación storefront = PR #364); ButtonStep=0.5m en Marketplace/ProductDetail.razor:167 con test bUnit activo que verifica el contrato 0.5 (ProductDetailPageTest) — el mix 0.5/0.1 quedó como decisión de producto en e3dc92fc ('quick-button increments stay as convenience'). Default de Step = CartItem.MinWeightQuantity = 0.01 kg. Por eso el PR NO escribe '0.1' a secas (sería falso): el comentario ahora nombra los valores por superficie y referencia #364. Docs-only, build verde, 54 tests Web en verde. Follow-up detectado, fuera de alcance: tests/ArggonStores.Web.Tests/Pages/ProductDetailPageTest.cs:107 dice '(ButtonStep contract, same as storefront)' pero el storefront usa 0.1 y esa página 0.5 — la paridad que afirma ese comentario no existe.

### 2026-09-19 @Arggon
Review verdict (coordinator): APPROVED. PR #460 — premisa del item estaba desactualizada (el comment ya habia sido reescrito por e3dc92fc un dia despues de crearse el item); el agente verifico TODOS los call sites antes de escribir y descubrio que '0.1 en todos lados' es falso (ProductDetail usa 0.5 real con test activo y decision de producto registrada) — documento valores por superficie en vez de escribir un comment falso. Ejemplo de como tratar una premisa rota. Follow-up del comment de test con paridad inexistente: fileado como task-repoint-productdetail-buttonstep-test-comment. Mergeado en dev.
