---
type: task
status: in_progress
id: task-issue-11
title: "issue #11: Tests: consolidar helpers de gating y quiescencia de storefront (duplicación StorefrontPageTest/StorefrontPaginationTest)"
assignee: Arggon
branch: feat/task-issue-11
parent: story-imported-issues
labels: [refactor, tests]
created: "2026-09-16"
updated: "2026-09-18"
claimed_at: "2026-09-18T21:46:38.464Z"
issue: 11
worktree_path: /home/arggon/Projects/ArggonStores-task-issue-11
---
Seguimiento del code review de #304 (PR #416, hallazgos M4/N6/N4/N5): los tests de respuestas obsoletas de storefront introdujeron ~90 líneas de helpers de fixtures en `StorefrontPageTest.cs` (148-219) que duplican la forma de los helpers de gating de `StorefrontPaginationTest.cs` (`SetupPagedProductsForPage`/`SetupDelayedProductsForPage`), y el bloque de construcción de `QueryResult<PaginatedResponse<...>>` está copiado 6 veces en el archivo.

Propuesta:

- Unificar en un hogar único (p. ej. `StorefrontPaginationTest` como dueño declarado de "staleness/cancellation semantics", o una clase base/helper compartido alineado con `StorefrontTestFixtures`):
  - un builder `MakeProductPage(params StorefrontProductDto[])` para el `QueryResult<PaginatedResponse<>>`
  - helpers de setup gated/inmediato parametrizados por matcher (categoría / búsqueda / página) en vez de 4-6 combinaciones copiadas
- Nombrar el idioma de quiescencia: `cut.WaitForAssertion(() => cut.Render())` (usado en `StorefrontPageTest.cs:865, 911, 962` y `StorefrontPaginationTest.cs:361`, y preexistente en `:297, :322`) es load-bearing — drena el trabajo encolado del renderer FIFO antes de los asserts siguientes, pero se lee como no-op. Extraer un helper `PumpUntilStaleResponseSettles()`/`WaitForQuiescence()` con comentario que explique por qué hace determinista el test.
- Opcional (N5): `CountProductCalls` lee `i.Arguments[1]` posicionalmente; un `It.Is<string?>(t => t == term)` sobrevive reordenamientos de firma.

**Criterios de aceptación**

- [x] Un solo hogar para los helpers de gating de storefront; cero bloques duplicados de construcción de `QueryResult<PaginatedResponse<>>` en los archivos de test de storefront
- [x] Helper nombrado para el patrón de quiescencia, usado por todos los sitios actuales (incluidos los preexistentes de paginación)
- [x] Los 6 tests de respuestas obsoletas (paging, select, clear, search, back/forward + cancelación) siguen verdes: `dotnet test tests/ArggonStores.Web.Tests --filter "FullyQualifiedName~Stale"` y suite completa verde
- [x] Sin flakiness: suite corrida 3 veces consecutivas sin fallos


---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #11

### 2026-09-18 @Arggon
Implementación completa en feat/task-issue-11 (PR a dev, ref #418).

Qué se hizo:
1. Hogar único: nuevo tests/ArggonStores.Web.Tests/Common/StorefrontGatingFixtures.cs (StorefrontTestFixtures.cs NO tocado — API pública intacta para la otra ola). Contiene: builder MakeProductPage(params)/MakeProductPage(int totalPages, params) vía QueryResultFixtures.Success; SetupProducts/SetupDelayedProducts (extensiones sobre Mock<IStorefrontService>) parametrizados por un StorefrontProductRequest matcher (Any/ForSearch/OnPage/InCategory — exacto por eje, incluidos null-categoría y búsqueda vacía; inmediato o diferido por TaskCompletionSource con throwOnRelease opcional para cancelación); y WaitForQuiescence (extensión IRenderedComponent) que nombra el idioma cut.WaitForAssertion(() => cut.Render()) con comentario de por qué drena la cola FIFO del renderer antes de los asserts.
2. Migración: 10 helpers locales eliminados (6 en StorefrontPageTest, 4 en StorefrontPaginationTest); 9 bloques QueryResult<PaginatedResponse<>> inline → 1 solo builder. Archivos de test: -166 líneas netas (+215 en el hogar compartido, ~la mitad doc). Test files: StorefrontPageTest -109 neto, StorefrontPaginationTest -57 neto.
3. Quiescencia: los 6 sitios (PageTest 3 + PaginationTest 3, incluidos los preexistentes :274/:299) usan cut.WaitForQuiescence().
4. N5 (opcional): CountProductCalls resuelve el argumento search por NOMBRE de parámetro (static SearchParameterIndex) en vez de Arguments[1] posicional — sobrevive reordenamientos de firma.
Desvío menor: InitialFetches_RunConcurrently conserva Setup explícito porque necesita el Callback de request-started (documentado in situ); usa el builder compartido para la respuesta, así el bloque QueryResult desaparece igual.

Gates:
- Filtro Stale exacto (--filter FullyQualifiedName~Stale): 8/8 verde; los 6 tests del ítem (5 Stale + CancelledRequest) verdes en filtro ampliado y en toda corrida completa.
- Suite completa 1371/1371 verde en múltiples corridas; 3 consecutivas sin fallos (serie final: 3x exit=0, 4s c/u).
- Nota ambiental: bajo carga pesada paralela (otros agentes compilando/testeando) se observaron 2 cuelgues de testhost EN EL ARRANQUE (antes de ejecutar cualquier test; matados por protocolo de contención) y 1 fallo de DashboardPageTest.Renders_MetricsFromMockedService — archivo NO tocado por esta rama, pasa 3/3 aislado: es la misma familia documentada en bug-debouncedsearch-bunit-test-is-flaky-under-load (race de visibilidad asíncrona: espera Contains(Total SKU) y aserta el resto sin WaitForAssertion). Sin relación con este cambio (no agrega clases/tests ni toca ese archivo).

Follow-up sugerido (no lo fileo por alcance): endurecer los asserts de DashboardPageTest.Renders_MetricsFromMockedService con WaitForAssertion o el patrón de quiescencia, e investigar el arranque de testhost bajo carga paralela.

### 2026-09-18 @Arggon
Review verdict (coordinator): APPROVED. PR #448 — hogar unico Common/StorefrontGatingFixtures.cs con matcher por eje + setups diferidos (TCS, throwOnRelease para cancelacion) + WaitForQuiescence documentando el idioma de drenado FIFO; duplicacion 9→0 bloques inline y 10→0 helpers locales (−166 lineas netas en tests); StorefrontTestFixtures.cs intacto (exclusion para ola B respetada); filtro Stale 8/8; suite verificada por mi: 1371/1371 en 4s + 3 corridas consecutivas del agente. Mergeado en dev. Issue GH #418 cerrado.
