---
type: bug
status: todo
id: bug-orders-stats-cards-clipean-en-md-con-sidebar
title: "Orders: stats cards clipean en md con sidebar"
parent: story-arggon-adoption
labels: [ui, blazor]
created: "2026-09-19"
updated: "2026-09-19"
---


<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/bug-orders-stats-cards-clipean-en-md-con-sidebar.md
  Leaves live only under a story. id is the filename stem: bug-orders-stats-cards-clipean-en-md-con-sidebar.
  CLI `arggon create bug orders-stats-cards-clipean-en-md-con-sidebar` adds the bug- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Orders: stats cards clipean en md con sidebar

## Context

<!-- What went wrong / how to reproduce. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-19 @Arggon
Detectado en smoke del PR #456 (pre-existente, fuera de su diff): a 768px con sidebar visible, el grid md:grid-cols-4 de metricas de /inventory/orders clipea textos (Pendier..., Ingreso $47...). Screenshot: /tmp/smoke-456/05-orders-tablet-768.png (efimero). Aceptacion: metricas legibles en el rango md-1024px.
