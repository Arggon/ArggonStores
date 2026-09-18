---
type: task
status: todo
id: task-issue-31
title: "issue #31: Web: simplificar gate ErrorsEqual en CartLiveRegionAnnouncer (detección de claves removidas)"
parent: story-imported-issues
labels: [enhancement]
created: "2026-09-16"
updated: "2026-09-16"
issue: 31
---
## Contexto
Follow-up menor del dead-code review de #291 (PR #381): en `CartLiveRegionAnnouncer.ComputeLiveMessages`, el chequeo `ErrorsEqual` en el fallthrough `_` solo es necesario para detectar claves **removidas** (presentes antes, ausentes ahora), que el diff forward no ve. Puede simplificarse a un chequeo explícito de "claves removidas" sin cambiar comportamiento (cobertura: 8 tests en `CartLiveRegionAnnouncerTest`).

## Nota
Cosmético, riesgo bajo de regresión en el camino count-unchanged; mantener solo si se toca el helper por otra razón.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #31
