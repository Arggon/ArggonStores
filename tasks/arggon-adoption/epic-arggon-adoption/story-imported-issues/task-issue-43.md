---
type: task
status: in_progress
id: task-issue-43
title: "issue #43: StorefrontCartAside: extraer lista de líneas y live-region announcer"
assignee: Arggon
branch: feat/task-issue-43
parent: story-imported-issues
labels: [refactor]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T15:33:42.908Z"
issue: 43
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-43
---
Follow-up from the #287 code review (SRP/escalabilidad).

`StorefrontCartAside.razor.cs` (~160 líneas) quedó como un monolito movido: header/badge, live region, sync indicator, saludo de cliente, errores por línea, líneas, totales, trigger de checkout y 3 suscripciones (Cart/CustomerSession/Toast).

**Proposal:** antes de la próxima feature sobre el carrito, extraer `StorefrontCartLines` (render de líneas con errores y controles de cantidad) y un announcer pequeño para la live region, dejando el aside como contenedor de layout.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #43
