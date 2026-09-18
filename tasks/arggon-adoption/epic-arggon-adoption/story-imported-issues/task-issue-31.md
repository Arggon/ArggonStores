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
Follow-up menor del dead-code review de #291 (PR #381): en `CartLiveRegionAnnouncer.ComputeLiveMessages`, el chequeo `ErrorsEqual` en el fallthrough `_` solo es necesario para detectar claves **removidas** (presentes antes, ausentes ahora), que el diff forward no ve. Puede simplificarse a un chequeo explícito de "claves removidas" sin cambiar comportamiento (cobertura: 8 tests en `CartLiveRegionAnnouncerTest`).

## Nota
Cosmético, riesgo bajo de regresión en el camino count-unchanged; mantener solo si se toca el helper por otra razón.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #31
