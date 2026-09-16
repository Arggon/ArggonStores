---
type: task
status: todo
id: task-issue-25
title: "issue #25: Tests: hardening de infraestructura de test (FakeLocalStorageModule, diagnóstico de TestWait, selectores restantes por texto)"
parent: story-imported-issues
labels: [blazor]
created: "2026-09-16"
updated: "2026-09-16"
issue: 25
---
### Contexto
Sugerencias no bloqueantes del code review de #295 (PR #392):

- **Extraer \`FakeLocalStorageModule\`**: \`CartStateTest.HandleSetItem\` combina 3 responsabilidades (persistir en \`_storage\`, registrar writes, señalizar gates). Extraer a una pequeña clase reutilizable reduciría estado disperso y sería DRY para futuros tests de servicio con localStorage.
- **Diagnóstico de \`TestWait.UntilAsync\`**: el \`TimeoutException\` no incluye qué condición falló ni el timeout usado; añadir descripción y usar \`Stopwatch\` en vez de \`DateTime.UtcNow\` (robusto ante ajustes de reloj). Además \`TestWait\` vive en \`LocalStorageTestInfrastructure.cs\` sin relación con LocalStorage — mover a \`TestWait.cs\`.
- **Migrar selectores por texto restantes en \`WeightEntryModalTest\`** (\`"Agregar al Carrito"`, \`"Cancelar"\`, líneas ~127/133) a \`data-testid\`, siguiendo issues hermanos #338 y #318.

### Tareas
- [ ] Extraer \`FakeLocalStorageModule\` (store + writes + signals)
- [ ] \`TestWait\`: parámetro \`description\`, \`Stopwatch\`, timeout en el mensaje; mover a archivo propio
- [ ] \`data-testid\` para botones "Agregar al Carrito" y "Cancelar" de \`WeightEntryModal\` + actualización del test

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #25
