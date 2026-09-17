---
type: task
status: in_progress
id: task-issue-56
title: "issue #56: Búsqueda: reemplazar System.Timers.Timer por debounce con Task.Delay + CancellationToken (testeable en bUnit)"
assignee: Arggon
branch: feat/task-issue-56
parent: story-imported-issues
labels: [blazor, refactor, performance]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T00:48:21.234Z"
issue: 56
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-56
---
### Problema
El debounce del storefront (`Storefront.razor.cs`) usa `System.Timers.Timer` de 500ms con callback `InvokeAsync(LoadProducts)`. El timer real hace que el debounce sea difícil de testear en bUnit: los tests actuales deben esperar el disparo real del timer con `WaitForAssertion` (margen 500ms vs timeout 1s), lo que agrega fragilidad en CI lento.

### Solución propuesta
- Reemplazar el timer por `Task.Delay(debounce, cts.Token)` + cancelación del delay previo, reutilizando el patrón de CTS ya existente (`disposeCts`).
- Alternativa: abstraer el delay para poder avanzarlo en tests.

### Verificación
- Test bUnit determinista del debounce (sin esperar timer real).
- Suite verde.

Origen: follow-up de #279 (code review de calidad).

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #56

### Acceptance
- [x] `System.Timers.Timer` eliminado de `Storefront.razor.cs`; el debounce usa `Task.Delay(500ms, TimeProvider, CancellationToken)` con CTS enlazado a `disposeCts` (cada tecla cancela el delay previo).
- [x] Comportamiento preservado: misma duración (500 ms), la búsqueda dispara solo tras el período de quietud; búsquedas inmediatas (categoría, paginación) sin cambios.
- [x] Dispose cancela el debounce pendiente — sin fetch ni escrituras de estado post-dispose.
- [x] Tests bUnit deterministas con `FakeTimeProvider`: (1) teclas rápidas → exactamente una búsqueda tras la quietud; (2) dispose a mitad de debounce → ningún fetch.
- [x] `dotnet build` (slnx raíz) y `dotnet test tests/ArggonStores.Web.Tests` en verde (944/944).

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #140: System.Timers.Timer eliminado; debounce Task.Delay(500ms, TimeProvider, cts) con CTS linkeado al disposal — cada tecla cancela el delay previo y Dispose cancela antes, sin fetch ni writes post-dispose. 2 tests deterministas con FakeTimeProvider (3 keystrokes → exactamente 1 búsqueda al terminar el quiet period; dispose mid-debounce → 0 fetches). Comportamiento preservado. Nota: [Inject] obligó a AddSingleton(TimeProvider.System) en 15 archivos de test — fricción documentada como hallazgo (helper compartido sugerido en task-issue-25). 944/944.
