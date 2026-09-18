---
type: bug
status: done
id: bug-product-detail-page-crashes-and-card-add-navigates-away
title: Product detail page crashes and card add navigates away
assignee: Arggon
branch: fix/bug-product-detail-page-crashes-and-card-add-navigates-away
parent: story-imported-issues
labels: [blazor, bug]
created: "2026-09-17"
updated: "2026-09-17"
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

### 2026-09-17 @Arggon
Review verdict + fix (coordinator): APPROVED y corregido en PR #143 (fix directo del coordinator por ser dos líneas quirúrgicas): (1) @page /product/{Id:guid} — los links de cards siempre usan Guid; URLs malformadas caen al default del router (nota: si se quiere EmptyState propio para malformados, bind string + TryParse es el follow-up); (2) @onclick:preventDefault añadido al wrapper del botón Agregar (stopPropagation solo no cancela la acción default del anchor). 18/18 tests objetivo verdes; fallos de suite completa en el worktree verificados como familia de flake order-dependiente (nombres cambian entre corridas, reproduce en dev limpio — task-issue-26). Re-smoke en curso.

### 2026-09-17 @Arggon
Verificación E2E post-fix (smoke delegado re-run, PASS 5/5 + ctrl+click): Agregar en card agrega sin navegar (POST 201, URL intacta); card body navega a /product/{id}?store= y la página renderiza completa (sin barra de error); add desde detalle funciona para unit (qty 1) y weight (0.5 kg con deducción de stock visible 99.6→99.1); not-found con guid nulo muestra el EmptyState sin crash; checkout invitado alcanzable (drawer + Finalizar Compra + form). Evidencia: /tmp/smoke-pd3-*.png. Nota: descripciones null en seed (limitación de datos, no defecto de render).
