---
type: task
status: in_progress
id: task-issue-26
title: "issue #26: Tests: investigar flake residual de muy baja frecuencia en Web.Tests (1 fallo en 46 corridas completas)"
assignee: Arggon
branch: feat/task-issue-26
parent: story-imported-issues
labels: [blazor]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T23:22:41.984Z"
issue: 26
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-26
---
### Problema
Durante la validación de #295 (branch \`arggon/issue-295-stabilize-flaky-bunit-tests\`), la suite completa \`tests/ArggonStores.Web.Tests\` falló 1 de 46 corridas completas (768/769). El fallo no pudo reproducirse ni identificarse (la corrida usaba output silencioso y no capturó el nombre del test); no matcheó ninguno de los dos tests objetivo de #295. 45/46 corridas siguientes: verde, incluyendo 2 tandas de 10 consecutivas.

### Tareas
- [ ] Determinar el test involucrado (corridas en CI con output detallado, o loop local con reporte por-test)
- [ ] Reproducir y estabilizar con el patrón del change \`2026-09-11-stabilize-flaky-bunit-tests-issue-295\` (waits deterministas, selectores estables, colecciones no-paralelas)

Referencia: PR #392, comment de validación en #295.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #26

### 2026-09-16 @Arggon
Datapoint (coordinator, review de PR #107, ola 2): se observó StorefrontCartStateTest.UndoRemoveAsync_RepriceUnchanged_DoesNotNotifyAgain fallar 1 vez en corrida completa (esperaba 0 notificaciones, hubo 2), verde aislado y en 4 corridas completas posteriores. Consistente con el flake residual de baja frecuencia que este ítem ya investiga — sumar a la evidencia.

### 2026-09-16 @Arggon
Datapoints de flake (coordinator, rondas 2-3): (1) AuthControllerTests.Login_RateLimit_WindowResetsAfterExpiry falló 1 vez en corrida completa durante el desarrollo de PR #118 — ventana fija de 10s del test vs latencia de seed; verde en corridas posteriores. (2) AccountPagesTest.Orders_HardLoad_SessionRestoresLate_RendersWithoutTestDrivenRerender (nuevo en PR #116) mostró 1 timeout de 5s bajo carga de suite completa, verde aislado y en re-run — posible sensibilidad al paralelismo del runner. Ambos de baja frecuencia; sumar a la investigación de este ítem.

### 2026-09-17 @Arggon
Datapoint (coordinator, review de PR #138): 1 fallo transitorio en corrida completa de Api.Tests durante el desarrollo (no capturó el nombre del test antes de dejar de reproducir; 2 corridas completas posteriores verdes + subset de carrito 66/66 constante). Posible flake de entorno/container — sumar a la evidencia si recurre.

### 2026-09-17 @Arggon
Actualizacion (coordinator, tras PR #176): la causa sospechada principal (cache esttico del modulo LocalStorage) fue eliminada y la contaminacion cruzada CartStateTest/StorefrontCartStateTest desaparecio en 3 corridas completas. PERO la familia no muere del todo: quedan flakes de TIMING independentes (Orders_HardLoad_SessionRestoresLate 1/3 corridas con WaitUntil de 5s; DebouncedSearch de #158 recurrio 1 vez; OverlappingScan/InitializeAsync/UndoRemoveAsync no recurrieron). Recomendacion: mantener abierto hasta 5 corridas verdes consecutivas; si queda solo el subconjunto de timing, cerrar este item y trackear cada test de timing como bug propio con budget de espera mayor o seams deterministas.
