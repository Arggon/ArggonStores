---
type: task
status: in_progress
id: task-issue-29
title: "issue #29: Web: inyectar TimeProvider en StorefrontCartAside para cooldown del retry sin reflection en tests"
assignee: Arggon
branch: feat/task-issue-29
parent: story-imported-issues
labels: [enhancement]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T15:05:50.727Z"
issue: 29
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-29
---
## Problema

El cooldown (1.5s, leading-edge) del botón "Reintentar" del carrito (implementado en #292 / PR #386) usa `DateTime.UtcNow` directo en `StorefrontCartAside.razor.cs`. Como ningún componente del repo inyecta un clock, el test `StorefrontCartAsideRetryTest` manipula el campo privado `_lastRetrySyncAttemptUtc` vía reflection para ser determinista.

Consecuencias: acoplamiento del test al nombre del campo (un rename lo rompe en runtime), fragilidad ante clock skew/backwards, y testabilidad subóptima.

## Propuesta

- Inyectar `TimeProvider` (o `Func<DateTime>`) en `StorefrontCartAside` y usar `FakeTimeProvider` en los tests, eliminando la reflection.
- Evaluar `Environment.TickCount64`/`Stopwatch` como base del cooldown si se prefiere evitar `DateTime` (robusto ante cambios de reloj).

## Contexto

Nit menor del code review de #292; deuda consciente documentada en `design.md` del change archivado `2026-09-11-disable-cart-retry-sync-button`.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #29
