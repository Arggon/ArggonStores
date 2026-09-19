---
type: task
status: in_progress
id: task-repoint-productdetail-buttonstep-test-comment
title: "ProductDetailPageTest: comment afirma paridad ButtonStep 'same as storefront' que no existe (0.5 vs 0.1)"
assignee: Arggon
branch: feat/task-repoint-productdetail-buttonstep-test-comment
parent: story-imported-issues
labels: [tests, documentation]
created: "2026-09-19"
updated: "2026-09-19"
claimed_at: "2026-09-19T17:37:43.292Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-repoint-productdetail-buttonstep-test-comment
---


<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-repoint-productdetail-buttonstep-test-comment.md
  Leaves live only under a story. id is the filename stem: task-repoint-productdetail-buttonstep-test-comment.
  CLI `arggon create task repoint-productdetail-buttonstep-test-comment` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# ProductDetailPageTest: comment afirma paridad ButtonStep 'same as storefront' que no existe (0.5 vs 0.1)

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] El comment del test describe el contrato real de ButtonStep (0.5 en product-detail por decisión de producto; 0.1 en storefront), sin afirmar paridad; sin cambios de asserts; `dotnet build` verde.

## Notes

### 2026-09-19 @Arggon
Corregido el comment del test (tests/ArggonStores.Web.Tests/Pages/ProductDetailPageTest.cs, ~:107): decía '(ButtonStep contract, same as storefront)' pero product-detail usa ButtonStep 0.5 y las superficies de storefront 0.1 (decisión de producto e3dc92fc, documentada por superficie en QuantityStepper desde PR #460). Ahora el comment describe el contrato real (0.5 en product-detail, 0.1 en storefront) sin afirmar paridad. Comment-only, cero cambios de asserts; dotnet build verde. PR abierto hacia dev.

### 2026-09-19 @Arggon
Review verdict (coordinator): APPROVED. PR #472 — valores verificados contra call sites antes de escribir; redaccion consistente con el doc comment por-superficie de #460; docs-only justificado. Residual senalado en ProductDetail.razor:161 con la misma imprecision: lo corrige el coordinator en micro-PR inmediato. Mergeado en dev.
