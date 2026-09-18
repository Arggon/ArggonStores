---
type: task
status: done
id: task-issue-26
title: "issue #26: Tests: investigar flake residual de muy baja frecuencia en Web.Tests (1 fallo en 46 corridas completas)"
assignee: Arggon
branch: feat/task-issue-26
parent: story-imported-issues
labels: [blazor]
created: "2026-09-16"
updated: "2026-09-17"
issue: 26
---
### Problema
Durante la validación de #295 (branch \`arggon/issue-295-stabilize-flaky-bunit-tests\`), la suite completa \`tests/ArggonStores.Web.Tests\` falló 1 de 46 corridas completas (768/769). El fallo no pudo reproducirse ni identificarse (la corrida usaba output silencioso y no capturó el nombre del test); no matcheó ninguno de los dos tests objetivo de #295. 45/46 corridas siguientes: verde, incluyendo 2 tandas de 10 consecutivas.

### Tareas
- [x] Determinar el test involucrado (corridas en CI con output detallado, o loop local con reporte por-test) — RESUELTO 2026-09-17: el flake residual converge en `SalesHistoryPageTest.DebouncedSearch_RapidKeystrokes_FiresSingleLoadAfterQuietPeriod` (2/4 corridas bajo carga concurrente; ver comment con tabla de evidencia). Ninguno de los demás nombres históricos recurrencia.
- [ ] Reproducir y estabilizar con el patrón del change \`2026-09-11-stabilize-flaky-bunit-tests-issue-295\` (waits deterministas, selectores estables, colecciones no-paralelas) — el fix determinista ya tiene precedencia exacta en-repo: `SearchDebounceTaskForTests` (Storefront.razor.cs + StorefrontPageTest); portarlo a SalesHistory como follow-up (ver comment).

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

### 2026-09-17 @Arggon
Cierre de investigacion (4 corridas completas de Web.Tests, branch feat/task-issue-26 sobre dev tip, dotnet 10.0.100, xUnit paralelo default; carga concurrente en la maquina por builds/tests de otro agente en worktree separado — condicion realista de 'bajo carga').

TABLA DE EVIDENCIA (suite completa: 1311 tests, TRX por corrida en /tmp/issue26-evidence):
| Corrida | Inicio (local) | Resultado | Test fallido | Error | Mecanismo de espera |
| 1 | 20:24:23 | 1310/1311 FAIL | SalesHistoryPageTest.DebouncedSearch_RapidKeystrokes_FiresSingleLoadAfterQuietPeriod | TimeoutException (5s WaitUntil): 'debounced load for the final term started' | FakeTimeProvider (debounce determinista) + poll wall-clock 5s sobre invocacion del mock |
| 2 | 20:26:20 (load 3.54) | 1311/1311 VERDE (4.74s) | — | — | — |
| 3 | 20:27:25 (load 2.19) | 1310/1311 FAIL | MISMO test, mismo error, mismo stack (WaitUntil.cs:26 / SalesHistoryPageTest.cs:201) | TimeoutException (5s) | idem corrida 1 |
| 4 | 20:29:10 (load 1.86) | 1311/1311 VERDE (5.27s) | — | — | — |

ANALISIS:
1. CONVERGENCIA: el flake residual ya NO rota entre nombres. En 4 corridas fallo UN SOLO test, 2 veces, siempre con el mismo stack. El resto del set historico NO recurrencia: OverlappingScan, InitializeAsync_AfterSubdomainChange, Orders_HardLoad_SessionRestoresLate, UndoRemoveAsync — 0 fallos en 4 corridas (cada uno 4/4 verde). La contaminacion cruzada por el static de LocalStorage sigue ausente (fix PR #176 sostiene).
2. CAUSA RAIZ DEL UNICO FLAKE RESTANTE: el test ya usa el seam FakeTimeProvider (el debounce de 500ms es determinista); lo que NO es determinista es la cola post-Advance: RunDebouncedSearchLoadAsync hace await InvokeAsync(LoadData) y el test sondea el mock con WaitUntil.WaitUntilAsync de 5s wall-clock. Bajo carga (thread pool / dispatcher del renderer congestionados), la continuacion no llego a invocar el mock dentro de los 5s — 2 de 4 corridas. Es exactamente la misma clase de bug que StorefrontPageTest ya resolvio (ver comentario en StorefrontPageTest.cs ~1017: 'polling the mock on a wall clock ... lost the race under full-suite parallel load — bug-debouncedsearch-bunit-test-is-flaky-under-load').
3. El flake es entonces una cola estrecha de timing con fix conocido, NO una causa sistemica nueva.

RECOMENDACIONES POR-TEST (para que el coordinador file los follow-ups — no creo items desde aca):
- SalesHistoryPageTest.DebouncedSearch_RapidKeystrokes_FiresSingleLoadAfterQuietPeriod [flakiness confirmada 2/4]: portar el seam ya existente en Storefront.razor.cs:564 (internal Task? SearchDebounceTaskForTests => searchDebounceTask;) a SalesHistory.razor (RunDebouncedSearchLoadAsync ya es la tarea; solo exponerla) y en el test reemplazar el WaitUntilAsync de 5s por: fakeTime.Advance(300); await cut.Instance.SearchDebounceTaskForTests; — patron identico a StorefrontPageTest.DebouncedSearch_RapidKeystrokes (lineas ~1021) y al port en curso a InventoryPage (task-port-deterministic-debounce-seam-to-inventorypagetest). SalesHistory NO queda cubierta por ese item: requiere su propio bug.
- Watchlist (no recurrencia, mecanismo conocido, sin accion por ahora): (a) AccountPagesTest.Orders_HardLoad_SessionRestoresLate — Task.Delay(50) de interleaving + WaitUntil 5s; fallo 1 vez historica. (b) CheckoutPageTest.OverlappingScan — 3x WaitForAssertion (1s bUnit); sin recurrencia. (c) StorefrontCartStateTest.UndoRemoveAsync_RepriceUnchanged / InitializeAsync_AfterSubdomainChange — ventana local de 1s (200x5ms); sin recurrencia.

CONCLUSION: la familia residual se redujo a UN test con UN mecanismo (poll wall-clock post-debounce) y fix determinista de precedencia en-repo. Cumples la condicion que el propio item fijo ('si queda solo el subconjunto de timing, cerrar este item y trackear cada test de timing como bug propio con seams deterministas'): recomendar CIERRE de task-issue-26 como resuelto (causa raiz identificada + fix dirigido trazeado como follow-up) una vez el coordinador file el bug de SalesHistory.

### 2026-09-17 @Arggon
CIERRE DE INVESTIGACION (coordinator): APPROVED el cierre segun la propia regla del item. Evidencia final (PR #218, 4 corridas completas de 1311 tests): la familia rotativa de flakes CONVERGIO a un solo test (SalesHistoryPageTest.DebouncedSearch, poll wall-clock de 5s, 2/4 corridas); los nombres historicos (OverlappingScan, InitializeAsync_AfterSubdomainChange, UndoRemoveAsync, Orders_HardLoad) NO recurrieron en 4/4 - la causa raiz principal (cache estatico del modulo, removida en #176) y la superficie DebouncedSearch de Storefront (seam de #158) estan resueltas. El subconjunto de timing restante queda trackeado en task-port-deterministic-debounce-seam-to-saleshistorypagetest (creado); el fix de InventoryPageTest aterrizo en #216.

### 2026-09-18 @Arggon
Auditoría 2026-09-18: este ítem está correctamente cerrado (investigación completa, causa raíz convergió a SalesHistoryPageTest.DebouncedSearch, follow-up trackeado en task-port-deterministic-debounce-seam-to-saleshistorypagetest). El issue GH #393 sigue ABIERTO — se recomienda cerrarlo referenciando este cierre de investigación y el follow-up.
