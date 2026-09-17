---
type: task
status: in_progress
id: task-issue-24
title: "issue #24: Telemetry: browser tracing never worked — decide: implement via ESM+bundler with real OTLP target, or remove"
assignee: Arggon
branch: feat/task-issue-24
parent: story-imported-issues
labels: [infrastructure]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T18:18:13.966Z"
issue: 24
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-24
---
### Contexto
Durante la validación del issue #296 se descubrió que los 8 scripts de OpenTelemetry en `wwwroot/index.html` apuntaban a URLs de jsdelivr que **devuelven 404** (esas versiones no publican builds UMD). El IIFE de inicialización nunca ejecutó y `window.OpenTelemetry` nunca existió: la telemetría browser nunca funcionó. Los scripts fueron removidos en la rama `arggon/issue-296-sri-cdn-scripts` (PR hacia dev).

### Decisión a tomar
1. **Implementar browser tracing de verdad**: ESM + bundler según la [guía oficial OTel JS Browser](https://opentelemetry.io/docs/languages/js/getting-started/browser) (instrumentación browser oficialmente *experimental*), con destino OTLP real:
   - dev: Aspire Dashboard / contenedor OTel Collector en el AppHost
   - prod: Collector o exporter a Azure Monitor
   - Nota: hoy `/v1/traces` no lo sirve nadie.
2. **O remover permanentemente** la idea de tracing browser (la telemetría server-side vía `ServiceDefaults` no se ve afectada).

### Criterios de aceptación
- Decisión documentada; si se implementa, spans browser visibles en el destino OTLP en dev y prod.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #24

### 2026-09-17 @Arggon
DECISION (producto, via coordinator): opcion (b) - REMOVER el tracing browser muerto (nadie sirve /v1/traces; OTel JS browser sigue experimental). La telemetria server-side via ServiceDefaults no se toca. Si en el futuro se quiere observabilidad de frontend, decidir junto con task-blazor-wasm-has-no-opentelemetry-observability-065 en un solo ADR cuando exista destino OTLP productivo.
