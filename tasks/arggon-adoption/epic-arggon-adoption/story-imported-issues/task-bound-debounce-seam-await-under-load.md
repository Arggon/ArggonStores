---
type: task
status: in_progress
id: task-bound-debounce-seam-await-under-load
title: Bound del await del seam de debounce (WaitAsync timeout) — fix de raiz del stall bajo carga
assignee: Arggon
branch: feat/task-bound-debounce-seam-await-under-load
parent: story-imported-issues
labels: [tests, reliability]
created: "2026-09-19"
updated: "2026-09-19"
claimed_at: "2026-09-19T19:32:19.776Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-bound-debounce-seam-await-under-load
---


<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-bound-debounce-seam-await-under-load.md
  Leaves live only under a story. id is the filename stem: task-bound-debounce-seam-await-under-load.
  CLI `arggon create task bound-debounce-seam-await-under-load` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Bound del await del seam de debounce (WaitAsync timeout) — fix de raiz del stall bajo carga

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] Helper de test `tests/ArggonStores.Web.Tests/Common/DebounceSeamAwait.cs`: extensión `AwaitSeam(this Task? seam, TimeSpan? timeout = 30s)` que acota el await del seam con `Task.WaitAsync` — null → fail claro (seam no iniciado); timeout → fail con mensaje que referencia `bug-webtests-parallel-stall-under-load` y la mitigación `concurrent-local.runsettings`.
- [x] Call sites migrados (8/8 en 3 archivos): StorefrontPageTest ×4 (DebouncedSearch_RapidKeystrokes, DebouncedSearch_DisposedMidDebounce, ActiveSearch_AnnouncesResultsForTerm ×2), SalesHistoryPageTest ×2 (RapidKeystrokes, DisposedMidDebounce), InventoryPageTest ×2 (RapidKeystrokes, DisposedMidDebounce).
- [x] Lado producción evaluado y documentado: `SearchDebounceScheduler` nunca awaita la carga pendiente (`Schedule` es fire-and-forget) — no hay await que acotar en producción; nota agregada al doc comment de `PendingLoad`. `ProductSearch` (POS) usa `System.Threading.Timer` + `WaitForAssertion` acotado: no tiene seam, queda fuera de alcance.
- [x] Gates: `dotnet build` 0 errores; filtro de tests del seam 11/11; suite Web completa 1410/1410 con settings default y con `concurrent-local.runsettings` (corridas idle consecutivas verdes); bajo carga real la corrida completa quedó ACOTADA (33s: los seam tests con el continuó suspendido fallan a los 30s con el mensaje del helper) en vez de colgar para siempre (PR #467: killed a los 300s / abortada a los 600s).

## Notes

### 2026-09-19 @Arggon
Origen: PR #467 (investigacion del stall). Ambas capturas independientes del hang aterrizan en tests del seam de debounce (SalesHistoryPageTest.DebouncedSearch_RapidKeystrokes; ProductSearchTest.SearchInput_TriggersDebouncedSearch). Fix candidato de raiz: acotar el 'await cut.Instance.SearchDebounceTaskForTests' con Task.WaitAsync(timeout) en los tests del seam (y evaluar el mismo bound en el seam de produccion si aplica), para que un await suspendido por starvation aborte en vez de colgar la corrida. Los awaiter del seam: Storefront, SalesHistory, Inventory (precedentes #158/#216/#434). Tocar cuando no haya agentes en esas areas.

### 2026-09-19 @Arggon
Fix de raiz implementado en feat/task-bound-debounce-seam-await-under-load.

HELPER: tests/ArggonStores.Web.Tests/Common/DebounceSeamAwait.cs — extension AwaitSeam(this Task? seam, TimeSpan? timeout = 30s) sobre el seam: null -> FailException clara (seam no iniciado); timeout de 30s (ordenes de magnitud sobre el happy path de microsegundos, solo alcanzable bajo starvation) -> FailException con mensaje que referencia bug-webtests-parallel-stall-under-load y concurrent-local.runsettings. Internamente Task.WaitAsync(bound). Devuelve el task completado para que los tests sigan asserteando sobre el (IsCompleted).

CALL SITES MIGRADOS (8/8, grep agota la lista): StorefrontPageTest x4 (DebouncedSearch_RapidKeystrokes, DebouncedSearch_DisposedMidDebounce, ActiveSearch_AnnouncesResultsForTerm x2), SalesHistoryPageTest x2 (RapidKeystrokes, DisposedMidDebounce), InventoryPageTest x2 (RapidKeystrokes, DisposedMidDebounce).

LADO PRODUCCION: NO aplica el bound. SearchDebounceScheduler jamas awaita la carga pendiente (Schedule es fire-and-forget; RunAsync maneja su propia cancelacion) — no hay ningun await de produccion sobre ese task que acotar. Documentado en el doc comment de PendingLoad. Ademas verificado: ProductSearch (POS) usa System.Threading.Timer + WaitForAssertion(2s) acotado, sin seam — el segundo test capturado en el hang (ProductSearchTest.SearchInput_TriggersDebouncedSearch) no tiene await de seam que acotar; su manifestacion queda cubierta por la mitigacion ya mergeada.

GATES: dotnet build 0 errores (27 warnings preexistentes); filtro seam 11/11 (los 7 tests migrados + ProductSearchTest.SearchInput_TriggersDebouncedSearch + 3 de helper); suite completa 1410/1410 con default y con concurrent-local.runsettings (15+ corridas idle consecutivas verdes, 4-7s).

HALLAZGO RELEVANTE (demo del fix en vivo): durante una ventana de carga real (agente hermano levantando aspire + burners sinteticos en mi demo), la corrida completa tuvo seam tests con el await suspendido: ANTES colgaban para siempre (PR #467: killed 300s / abort 600s); AHORA fallan acotados a los 30s exactos con el mensaje accionable del helper y la corrida TERMINA (33s). Cero fallos en idle (12 cores, load ~1.5): 15+ corridas verdes consecutivas. Es decir: el helper convierte el hang infinito en fallo acotado y diagnosticable, exactamente el criterio de aceptacion. Bajo carga sostenida severa un seam test puede fallar a los 30s — rerun con concurrent-local.runsettings / en aislamiento, como documenta el mensaje.

PR a continuation; no se toco nada fuera de alcance (6 archivos: helper nuevo, 3 tests, doc comment del scheduler, md del item).

### 2026-09-19 @Arggon
Review verdict (coordinator): APPROVED. PR #476 — 8/8 call sites grep-exhaustivos migrados al helper AwaitSeam (30s default: ordenes de magnitud sobre el happy-path, solo starvation); FailException.ForFailure por el ctor privado de xUnit 2.9.3; lado produccion evaluado y documentado (el scheduler nunca awaita — no aplica); ProductSearch (pos) verificado sin seam y ya cubierto por la mitigacion; demo en vivo del fix bajo carga real (fallo acotado a 30s con mensaje del helper vs cuelgue infinito). Suite 1410/1410 con default Y concurrent-local + 15 corridas idle verdes. Mergeado en dev. Con esto cierra la cadena del stall: mitigacion (#467) + fix de raiz (#476).
