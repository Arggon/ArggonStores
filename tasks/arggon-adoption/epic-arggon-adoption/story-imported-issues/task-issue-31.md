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

### 2026-09-18 @Arggon
Rediseño del gate listo en feat/task-issue-31. Antes: el fallthrough _ (count sin cambios) usaba 'alertMessage.Length == 0 && ErrorsEqual(previous, new)' — igualdad profunda (conteo + contenido por clave) cuya única función real era detectar claves removidas que el diff forward no ve. Después: dos predicados explícitos — hasNewOrChangedErrors (diff forward: clave nueva o contenido reemplazado) y hasRemovedErrors (claves de previousErrors ausentes en newErrors) — con status QuantityUpdated si alguno dispara y silencio si el set es idéntico; el helper privado ErrorsEqual se eliminó. Equivalencia verificada caso por caso (incluye el edge de DisplayMessage vacío, donde alertMessage.Length no es un proxy válido de 'hay cambios': por eso los predicados son de claves, no del mensaje). Comportamiento observable idéntico: los 9 tests preexistentes pasan sin tocarlos; se agregaron 2 pins de huecos (remoción parcial entre varias claves y remoción+alta en la misma transición). Suite Web.Tests: 1373 passed / 0 failed; arggon validate verde. PR a dev por abrir.

### 2026-09-18 @Arggon
Review verdict (coordinator): APPROVED. PR #444 — equivalencia ErrorsEqual ⟺ !hasNewOrChanged && !hasRemoved verificada exacta; IsNewOrChanged deduplica el forward-diff; el guard viejo por alertMessage.Length era redundante y el caso changed-with-empty-DisplayMessage se preserva; 2 pins nuevos cubren los huecos (remoción parcial con count igual, remoción+clave nueva). Suite 1373/1373. Mergeado en dev. Issue GH #385 cerrado.
