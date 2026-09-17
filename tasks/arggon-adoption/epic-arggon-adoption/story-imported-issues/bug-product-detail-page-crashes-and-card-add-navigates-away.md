---
type: bug
status: in_progress
id: bug-product-detail-page-crashes-and-card-add-navigates-away
title: Product detail page crashes and card add navigates away
assignee: Arggon
branch: fix/bug-product-detail-page-crashes-and-card-add-navigates-away
parent: story-imported-issues
labels: [blazor, bug]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T01:18:58.752Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-bug-product-detail-page-crashes-and-card-add-navigates-away
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/bug-product-detail-page-crashes-and-card-add-navigates-away.md
  Leaves live only under a story. id is the filename stem: bug-product-detail-page-crashes-and-card-add-navigates-away.
  CLI `arggon create bug product-detail-page-crashes-and-card-add-navigates-away` adds the bug- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Product detail page crashes and card add navigates away

## Context

<!-- What went wrong / how to reproduce. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-17 @Arggon
Origen: smoke E2E delegado de task-issue-20 (PR #142 ya mergeado). Dos defectos: (1) ProductDetail.razor declara @page /product/{Id} SIN constraint :guid — el router pasa el string crudo a [Parameter] Guid Id y lanza Arg_InvalidCastException que TUMBA la app (barra roja unhandled error) en CUALQUIER /product/*, repro 5/5 incluido not-found (el EmptyState nunca corre). (2) ProductCard: @onclick:stopPropagation en el wrapper del botón Agregar no cancela la acción default del anchor contenedor (la navegación del link es una acción default que requiere preventDefault, no basta cortar propagación) — clic en Agregar navega al detalle además de agregar, rompiendo el flujo primario del catálogo. bUnit no atrapa ninguno: renderiza componentes directos (sin router) y no modela default actions del DOM. Evidencia: /tmp/smoke-pd-*.png; consola: crit WebAssemblyRenderer[100]. El anchor en sí, ctrl+click y el debounce de búsqueda (#140) funcionan bien.
