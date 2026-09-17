---
type: task
status: in_progress
id: task-issue-13
title: "issue #13: Web: evaluar subir la duración por defecto del toast de 3s a 5s (WCAG 2.2.1 Timing Adjustable)"
assignee: Arggon
branch: feat/task-issue-13
parent: story-imported-issues
labels: [enhancement, blazor]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T17:59:23.548Z"
issue: 13
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-13
---
### Contexto

Open question deliberado del change archivado `2026-09-14-update-toast-a11y-and-cleanup` (issue #300, design.md): se mantuvo el default en 3000 ms para no alterar el timing visible en un change de limpieza.

### Base

- El único número concreto en la documentación oficial es el **toast de 5 segundos** del ejemplo de [WCAG 2.2.1 Timing Adjustable](https://www.w3.org/WAI/WCAG22/Understanding/timing-adjustable.html).
- Con 3s la conformidad descansa en la cláusula de "medios alternativos" (el carrito muestra el ítem agregado) + botón de cerrar + duración clampeda a [2000, 10000] ms.
- Con 5s, la duración misma pasa a ser el argumento primario de conformidad; [APG Alert](https://www.w3.org/WAI/ARIA/apg/patterns/alert/) recomienda además evitar auto-dismiss siempre que se pueda.

### Decisión a tomar (producto/UX)

Subir el default de `ToastService.Show` de 3000 → 5000 ms (impacto: todos los toasts del storefront viven 2s más). Clamp y contrato persistente (`<= 0`) quedan como están.

### Verificación

- Si se acepta: actualizar default + tests que asumen 3000 (`ToastServiceTest` usa duraciones explícitas, revisar asserts que dependan del default), y anotar la decisión en `IToastService`.

### Acceptance

- [x] Default de `ToastService.Show` / `IToastService.Show` sube de 3000 → 5000 ms (ambas firmas sincronizadas).
- [x] Clamp [2000, 10000] ms y contrato persistente (`<= 0`) intactos.
- [x] Test que asumía el default actualizado: `ToastServiceTest.Show_FiresOnChangeOnce_AndAutoDismissFiresItAgain` avanza 5000 ms y quedan los tests de duraciones explícitas sin cambios.
- [x] Decisión anotada en `IToastService.Show` (remarks: WCAG 2.2.1 Timing Adjustable, fecha 2026-09-17, task-issue-13).
- [x] `dotnet build` verde y `ArggonStores.Web.Tests` verde (1253/1253).

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #13

### 2026-09-17 @Arggon
DECISION (producto, via coordinator): subir el default de 3000 a 5000 ms (el ejemplo de WCAG 2.2.1 pasa a ser el argumento primario de conformidad). Actualizar default + tests que asuman 3000 + anotar en IToastService. Clamp y contrato persistente intactos.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #195: default 3000->5000 en ambas firmas (IToastService + ToastService) con remarks de decision (WCAG 2.2.1); clamp y contrato persistente intactos; unico test default-dependiente actualizado. Hallazgos: (1) el arggon dist estaba stale (convencion v3 vs v4) - recompilado por el agente, avisar al resto; (2) quedan 2 defaults de 3000ms fuera de IToastService (param Duration de Toast.razor para uso standalone, y Task.Delay local de Inventory) - uniformar a 5s seria follow-up si se quiere consistencia total.
