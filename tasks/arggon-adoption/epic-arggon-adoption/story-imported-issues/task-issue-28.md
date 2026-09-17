---
type: task
status: in_progress
id: task-issue-28
title: "issue #28: Storefront: carrera del timer de Undo puede descartar una oferta recién creada (DismissPendingUndo sin gate)"
assignee: Arggon
branch: feat/task-issue-28
parent: story-imported-issues
labels: [enhancement]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T00:19:04.995Z"
issue: 28
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-28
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

## Acceptance
- [x] Test rojo primero: con FakeTimeProvider, un expiry del timer armado para la oferta A NO descarta la oferta B que la reemplazó (`StorefrontCartAsideUndoTimerTest.TimerExpiry_AfterNewerOfferReplacedOld_DiscardsOnlyTheNewOffer`).
- [x] Gate de identidad en el state: `DismissPendingUndo(StorefrontRemovedLineSnapshot expected)` compara por referencia y solo limpia si la oferta vigente es la esperada (`StorefrontCartStateTest.DismissPendingUndo_GatedOverload_ClearsOnlyTheExpectedOffer`).
- [x] El aside captura la oferta al armar el timer (`_timerOffer`) y descarta vía el overload gated; el dismiss explícito del usuario (botón) conserva el ungated.
- [x] Timing de UX sin cambios: ventana de 8s intacta; delay ahora vía `Task.Delay(TimeSpan, TimeProvider, CancellationToken)` (patrón ToastService).
- [x] Suite completa `tests/ArggonStores.Web.Tests` verde: 931/931 (baseline dev: 928 + 3 nuevos).
- [x] `dotnet build` (slnx raíz): 0 errores.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #137: carrera real explicada (callback ya-elapsed past Task.Delay ve la oferta NUEVA porque DismissPendingUndo no tenía gate); fix: gate por identidad de referencia (compare-and-clear con snapshot esperado — no igualdad de record, dos remociones son ofertas distintas) + el timer captura la oferta que arma; Task.Delay con TimeProvider testeable (fallback System) tras descubrir que [Inject] TimeProvider? rompe 98 tests bUnit por requerir registro DI — decisión documentada. Red→verde con FakeTimeProvider; 931/931.
