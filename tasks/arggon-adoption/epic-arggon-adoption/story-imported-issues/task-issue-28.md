---
type: task
status: todo
id: task-issue-28
title: "issue #28: Storefront: carrera del timer de Undo puede descartar una oferta recién creada (DismissPendingUndo sin gate)"
parent: story-imported-issues
labels: [enhancement]
created: "2026-09-16"
updated: "2026-09-16"
issue: 28
---
## Problema
Entre la creación de un nuevo snapshot de undo (`RemoveItemCoreAsync`) y el reinicio del timer en el aside hay un `await` del sync al servidor. Si el timer de 8s de la oferta anterior expira justo en esa ventana, su callback ve `PendingUndo != null` y llama a `DismissPendingUndo()`, que es intencionalmente ungated, descartando la oferta nueva.

## Propuesta
Hacer compare-and-clear en el state container: `DismissPendingUndo(StorefrontRemovedLineSnapshot expected)` (o equivalente) que solo limpie si la oferta vigente es la que se quiere descartar.

## Contexto
Follow-up del code review del PR #389 (issue #293, change `add-storefront-cart-line-remove-undo`, finding no-bloqueante #1).

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #28
