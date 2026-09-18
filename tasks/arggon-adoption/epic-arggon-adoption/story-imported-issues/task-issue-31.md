---
type: task
status: in_progress
id: task-issue-31
title: "issue #31: Web: simplificar gate ErrorsEqual en CartLiveRegionAnnouncer (detección de claves removidas)"
assignee: Arggon
branch: feat/task-issue-31
parent: story-imported-issues
labels: [enhancement]
created: "2026-09-16"
updated: "2026-09-18"
claimed_at: "2026-09-18T21:46:34.988Z"
issue: 31
worktree_path: /home/arggon/Projects/ArggonStores-task-issue-31
---
## Contexto
Follow-up del dead-code review de #291 (PR #381): en `CartLiveRegionAnnouncer.ComputeLiveMessages`, el fallthrough `_` del pattern-match usaba un gate de igualdad profunda (`ErrorsEqual`, comparación de conteo + contenido por clave) para detectar claves removidas de forma indirecta. La semántica real del gate era: "con count sin cambios, anunciar solo si el set de errores cambió (claves nuevas, reemplazadas o removidas); silencio si es idéntico". Se reemplaza por detección explícita: `hasNewOrChangedErrors` (diff forward, ya existente) + `hasRemovedErrors` (claves de `previousErrors` ausentes en `newErrors`), eliminando el helper `ErrorsEqual`.

## Aceptación
- [x] El gate `ErrorsEqual` del fallthrough `_` fue reemplazado por detección explícita de claves removidas (`hasRemovedErrors`) junto al diff forward (`hasNewOrChangedErrors`); el helper `ErrorsEqual` ya no existe.
- [x] Comportamiento observable idéntico: los 9 tests preexistentes de `CartLiveRegionAnnouncerTest` pasan sin modificación (contrato).
- [x] Tests nuevos pinnean los huecos de cobertura: remoción parcial entre varias claves (`PartiallyRemovedErrors_WithUnchangedCount_StillAnnounceQuantityUpdate`) y remoción + clave nueva en la misma transición (`RemovedErrorReplacedByNewKey_WithUnchangedCount_AnnouncesNewError`).
- [x] Suite completa `ArggonStores.Web.Tests` verde: 1373 passed / 0 failed (11 en `CartLiveRegionAnnouncerTest`).
- [x] `arggon validate` verde antes del commit; sin cambios fuera de alcance (no se tocó `StorefrontCartState.cs`).

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #31
