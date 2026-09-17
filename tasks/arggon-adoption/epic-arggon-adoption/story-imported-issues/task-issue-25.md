---
type: task
status: in_progress
id: task-issue-25
title: "issue #25: Tests: hardening de infraestructura de test (FakeLocalStorageModule, diagnóstico de TestWait, selectores restantes por texto)"
assignee: Arggon
branch: feat/task-issue-25
parent: story-imported-issues
labels: [blazor]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T04:58:06.913Z"
issue: 25
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-25
---
### Contexto
Sugerencias no bloqueantes del code review de #295 (PR #392):

- **Extraer \`FakeLocalStorageModule\`**: \`CartStateTest.HandleSetItem\` combina 3 responsabilidades (persistir en \`_storage\`, registrar writes, señalizar gates). Extraer a una pequeña clase reutilizable reduciría estado disperso y sería DRY para futuros tests de servicio con localStorage.
- **Diagnóstico de \`TestWait.UntilAsync\`**: el \`TimeoutException\` no incluye qué condición falló ni el timeout usado; añadir descripción y usar \`Stopwatch\` en vez de \`DateTime.UtcNow\` (robusto ante ajustes de reloj). Además \`TestWait\` vive en \`LocalStorageTestInfrastructure.cs\` sin relación con LocalStorage — mover a \`TestWait.cs\`.
- **Migrar selectores por texto restantes en \`WeightEntryModalTest\`** (\`"Agregar al Carrito"`, \`"Cancelar"\`, líneas ~127/133) a \`data-testid\`, siguiendo issues hermanos #338 y #318.

### Tareas
- [x] Extraer \`FakeLocalStorageModule\` (store + writes + signals)
- [x] \`TestWait\`: parámetro \`description\`, \`Stopwatch\`, timeout en el mensaje; mover a archivo propio
- [x] \`data-testid\` para botones "Agregar al Carrito" y "Cancelar" de \`WeightEntryModal\` + actualización del test

### Acceptance
- **FakeLocalStorageModule**: extraído a \`tests/ArggonStores.Web.Tests/Common/FakeLocalStorageModule.cs\` — combina store en memoria (getItem/setItem sobre un mismo diccionario), registro de writes en orden (\`SetItemWrites\`, \`LastSetItemPayload\`), señales de completación (\`SetItemWriteSignals\`) y gate de concurrencia (\`ArmSetItemGate\`/\`CompleteSetItemGate\`), todo documentado con los invariantes originales. \`CartStateTest\` refactorizado para usarlo (~60 líneas de estado disperso eliminadas); semántica de tests intacta.
- **TestWait**: movido a \`tests/ArggonStores.Web.Tests/TestWait.cs\`; nuevo parámetro opcional \`description\`; \`Stopwatch\` en vez de \`DateTime.UtcNow\`; el \`TimeoutException\` incluye la condición fallida y el timeout usado (ms).
- **data-testid**: \`PosAddItemModalLayout.razor\` ahora expone \`data-testid="pos-item-modal-confirm"\` y \`data-testid="pos-item-modal-cancel"\` (compartidos por WeightEntryModal y UnitProductModal, mismos issues hermanos #338/#318). Migrados \`WeightEntryModalTest\` (líneas ~127/133) y también \`UnitProductModalTest\` (mismo patrón, mismo layout).
- **Adiciones aprobadas por el coordinador**: (a) \`tests/Common/TestTimeProviderRegistration.cs\` — helper \`Services.AddTimeProvider()\` /\ \`AddTimeProvider(fakeTimeProvider)\` para el registro [Inject] TimeProvider en bUnit (demostrado en \`StorefrontCartUndoTest\` y \`StorefrontCartCheckoutButtonTest\`); (b) \`tests/Common/QueryResultFixtures.cs\` — factories \`Success\`/\`Failure\`/\`Loading\` con named args (evita el bug de orden posicional del ctor, PR #142; demostrado en \`ProductSearchTest\` y \`DashboardPageTest\`).
- **Build/test**: \`dotnet build ArggonStores.slnx\` 0 errores; \`dotnet test tests/ArggonStores.Web.Tests\` 1008/1008 passed.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #25

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #161: los tres sub-tasks del body (FakeLocalStorageModule extraido a Common con in-memory store + write log + gates y CartStateTest migrado; TestWait independiente con Stopwatch + mensajes con condicion y timeout; selectores por texto migrados a data-testid en el layout compartido de los modals POS) + las dos adiciones aprobadas (AddTimeProvider helper y QueryResultFixtures con demo sites). 1008/1008. Follow-up archivado: quedan 2 selectores Cancelar por texto en tests de modals fuera del layout compartido.
