---
type: task
status: in_progress
id: task-blazor-wasm-has-no-opentelemetry-observability-065
title: Blazor WASM has no OpenTelemetry (observability-065)
assignee: Arggon
parent: story-arggon-adoption
labels: [infrastructure]
created: "2026-09-16"
updated: "2026-09-19"
claimed_at: "2026-09-19T16:23:04.670Z"
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-blazor-wasm-has-no-opentelemetry-observability-065.md
  Leaves live only under a story. id is the filename stem: task-blazor-wasm-has-no-opentelemetry-observability-065.
  CLI `arggon create task blazor-wasm-has-no-opentelemetry-observability-065` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Blazor WASM has no OpenTelemetry (observability-065)

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-16 @Arggon
Origen: ola W02 (PR #89). `spec-observability-065` requiere telemetría del frontend Blazor WASM, pero el proyecto no referencia ningún paquete OTel ni instrumentación (verificado contra src/blazor). Relacionado: los service names explícitos `arggonstores-api`/`arggonstores-pos` tampoco se configuran en ningún lado (el dashboard muestra `api`/`pos`) — incluir el naming al instrumentar. Spec marcada con el gap; decidir: implementar OTel cliente (OTLP) o ajustar la spec al alcance real.

### 2026-09-17 @Arggon
Nota del coordinator (decision registrada, relay de PR #198 / task-issue-24): el tracing browser fue REMOVIDO permanentemente (2026-09-17) - nadie servia /v1/traces y OTel JS browser sigue experimental. Cualquier observabilidad de frontend futura debe decidirse en un UNICO ADR conjunto con este item, y solo cuando exista un destino OTLP productivo. La spec observability-065 ya lleva la nota; este item queda pendiente de esa decision futura (no de implementacion inmediata).

### 2026-09-18 @Arggon
Cierre en GH: el issue #395 (Telemetry: browser tracing never worked — decide) fue cerrado el 2026-09-18 referenciando la decisión registrada acá (browser tracing removido permanentemente; si se retoma OTLP será via ADR único).

### 2026-09-19 @Arggon
DECISION (coordinator, 2026-09-19): CERRAR SIN IMPLEMENTAR — la decisión ya estaba registrada en el body (2026-09-17): browser tracing (OTel) REMOVIDO permanentemente del frontend (los scripts nunca funcionaron — 404s); si el producto alguna vez requiere observabilidad de browser, se hará via un ÚNICO ADR de OTLP que reuna target, transporte y presupuesto — no como resurrección incremental de los scripts. El issue GH asociado (#395) ya fue cerrado el 2026-09-18 con esta decisión. Este ítem queda done como registro del standing decision; no hay trabajo que ejecutar.
