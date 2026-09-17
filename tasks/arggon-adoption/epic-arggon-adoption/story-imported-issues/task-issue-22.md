---
type: task
status: in_progress
id: task-issue-22
title: "issue #22: UI: Button primitive sin cursor pointer (Tailwind v4 preflight deja <button> en cursor: default)"
assignee: Arggon
branch: feat/task-issue-22
parent: story-imported-issues
labels: [ux]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T09:04:28.829Z"
issue: 22
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-22
---
### Problema
Detectado en el smoke manual de #297 (PR #398): el primitivo `Components/UI/Button.razor` nunca definió `cursor: pointer`; Tailwind v4 preflight deja los `<button>` en `cursor: default`. Los botones primarios del design system (p.ej. "Agregar" del ProductCard) muestran flecha en desktop en vez de mano.

### Opciones
- Agregar `cursor: pointer` al `baseStyles` del primitivo (un solo punto, heredan todos los botones).
- O decidir conscientemente no hacerlo: la affordance real viene del diseño visual (hover/scale ya verificados), no del cursor (ver debate: https://uxdesign.cc/buttons-shouldnt-have-a-hand-cursor-part-2-4a6e1c8423a5).

Relacionado: #299 (endurecimiento del splat de UI/Button).

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #22
