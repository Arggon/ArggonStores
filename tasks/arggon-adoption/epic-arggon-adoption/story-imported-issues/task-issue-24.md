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

### 2026-09-17 @Arggon — Acceptance (option b executed)

Decision: option (b) — browser tracing removed permanently; server-side telemetry via ServiceDefaults untouched.

Inventory (what actually existed on 2026-09-17):
- The 8 dead jsdelivr OTel `<script>` tags and the init IIFE were already removed from `src/blazor/ArggonStores.Web/wwwroot/index.html` by the merged issue-296 work (commit 32578cf0); nothing dead remained in code.
- Verified clean (zero hits): `package.json` (no OTel deps), `ArggonStores.Web.csproj` (no OTel refs), `Directory.Packages.props` (only the five LIVE server-side OTel packages), `wwwroot/js/*`, `wwwroot/lib/` (only vendored pdfjs), `wwwroot/appsettings*.json`, no `window.OpenTelemetry` anywhere, no jsdelivr in any live code/config.
- False positives excluded: `Models/Common.cs` / `Services/AuthState.cs` (`RootElement`, `RemoteLogout` substring matches), vendored `pdfjs/pdf.worker.mjs`, `.csproj.lscache` (`System.Diagnostics.Tracing.dll` BCL name in a C# Dev Kit cache).
- Remaining dead surface was documentation only: `docs/specs/spec-observability-065.md` framed browser OTel as a "Known gap (pending task)", and `docs/specs/spec-frontend-cdn-independence-051.md` referenced a nonexistent live `design.md`.

Removals / fixes in this PR:
- `docs/specs/spec-observability-065.md`: gap note retitled "decided — not pending work" and now records the permanent-removal decision (task-issue-24, 2026-09-17), the reasons (404 jsdelivr URLs, nobody serves `/v1/traces`, OTel JS browser experimental), and the future-ADR path; verification checklist line no longer says browser correlation is "pending".
- `docs/specs/spec-frontend-cdn-independence-051.md`: dangling "see design.md" pointer replaced with the archived design path (`backup/2026-09-16/openspec/changes/archive/2026-09-11-add-sri-selfhost-cdn-assets/design.md`) plus the task-issue-24 decision reference.

Verified live and untouched: `aspire/ArggonStores.ServiceDefaults/Extensions.cs` (`AddOpenTelemetry` for logs/traces), OTLP exporter pin 1.17.0 in `Directory.Packages.props`, and the host-project OTel package references (spec-dependency-security-048, spec-service-defaults-098 scenarios).

Evidence: `dotnet build` at root — 0 errors; `dotnet test tests/ArggonStores.Web.Tests` — Failed: 0, Passed: 1253. Docs-only change (smoke gate exempt per docs/engineering.md).

Future-ADR note (for the coordinator to relay): when frontend observability is wanted, decide it in a single ADR together with `task-blazor-wasm-has-no-opentelemetry-observability-065`, only once a production OTLP destination exists. This note could not be added to the 065 tracker item (tracker mutations restricted to this item's file).

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #198: resultado documental - el JS muerto YA HABIA SIDO removido por el trabajo de issue-296; la superficie restante era documentacion (spec 065 formulaba el gap como pendiente, referencia rota a design.md en spec 051) - ambas corregidas con la decision permanente y el camino futuro (ADR conjunto con 065 cuando exista destino OTLP prod). Server-side OTel verificado vivo e intacto. 1253/1253.
