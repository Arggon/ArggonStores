---
type: task
status: in_progress
id: task-align-weight-quantities-to-two-decimals
title: Align weight quantities to two decimals
assignee: Arggon
branch: feat/task-align-weight-quantities-to-two-decimals
parent: story-arggon-adoption
labels: [blazor, api, reliability]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T18:18:04.068Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-align-weight-quantities-to-two-decimals
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-align-weight-quantities-to-two-decimals.md
  Leaves live only under a story. id is the filename stem: task-align-weight-quantities-to-two-decimals.
  CLI `arggon create task align-weight-quantities-to-two-decimals` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Align weight quantities to two decimals

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
DECISION DE PRODUCTO (2026-09-17): el paso canonico de peso pasa de 0.1 (fijado en #153) a HASTA DOS DECIMALES - la recepcion de stock acepta 2 decimales y es correcto; carrito, venta y UI se alinean a la misma regla. Alcance: (1) Shared: reemplazar WeightQuantityStep/IsOnStep/SnapToStep por MaxWeightDecimalPlaces=2 + validacion de hasta-2-decimales; (2) CartService: la validacion de multiplo-de-step vuelve a la regla de <=2 decimales; (3) SaleService: idem (hoy valida multiplo); (4) QuantityStepper: snap a 0.01 (botones rapidos 0.5 se mantienen como conveniencia); (5) SnapOffStepQuantitiesForSync de #190 pasa a la grilla de 2 decimales (1.55 pasa a ser valido); (6) Tests: actualizar los que pinnearon 1.55->1.6 y boundaries; (7) Specs: 095, 115, 081, 138 alineadas; cierra task-unify-receiptservice-weight-decimals-with-sale-step (recepcion ya cumple).
