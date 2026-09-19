---
type: task
status: in_progress
id: task-correct-buttonrazor-comment-on-cursor-default-cause
title: Correct Button.razor comment on cursor default cause
assignee: Arggon
branch: feat/task-correct-buttonrazor-comment-on-cursor-default-cause
parent: story-arggon-adoption
labels: [blazor, cleanup]
created: "2026-09-17"
updated: "2026-09-19"
claimed_at: "2026-09-19T16:19:31.825Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-correct-buttonrazor-comment-on-cursor-default-cause
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-correct-buttonrazor-comment-on-cursor-default-cause.md
  Leaves live only under a story. id is the filename stem: task-correct-buttonrazor-comment-on-cursor-default-cause.
  CLI `arggon create task correct-buttonrazor-comment-on-cursor-default-cause` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Correct Button.razor comment on cursor default cause

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] Button.razor comment attributes the `<button>` default arrow cursor to the browser UA stylesheet, not the Tailwind preflight; issue #22 reference kept
- [x] Claim verified against tailwindcss 4.3.3: `preflight.css` has no cursor rule for `button`; in the generated `wwwroot/css/app.css` the only button cursor rules are the project's own `@layer base` `button:not(:disabled){cursor:pointer}` (from Styles/app.css) and the `.cursor-pointer` utility
- [x] No behavior change: `cursor-pointer` / `disabled:cursor-not-allowed` classes untouched; `dotnet build` green (0 errors)
- [x] `arggon validate` green; correction recorded on the item via `arggon comment`; PR open to dev

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #211 (task-add-cursor-pointer). El comment de Button.razor (de #173) atribuye el cursor default al preflight de Tailwind - en tailwindcss 4.3.3 el preflight NO tiene regla de cursor para button (la flecha default es del UA del browser). Corregir el comment (una linea); el fix en si sigue correcto.

### 2026-09-19 @Arggon
Corregido el comment de Button.razor (una linea de causa, estilo del archivo preservado, ref issue #22 mantenida). Antes: 'restores the hand cursor Tailwind v4 preflight removed from <button>'. Despues: 'the default arrow on <button> is the browser UA stylesheet, not Tailwind preflight (4.3.3 sets no cursor rule for button; issue #22)'. Verificacion del claim: (1) node_modules/tailwindcss 4.3.3 preflight.css - los unicos selectores button son el form-reset (font/color/opacity) y 'appearance: button'; ninguna declaracion cursor (la unica mencion de cursor es un comentario sobre spin buttons de Safari); (2) wwwroot/css/app.css generado - las unicas reglas cursor para button son la regla propia del proyecto en @layer base 'button:not(:disabled){cursor:pointer}' (de Styles/app.css, task-add-cursor-pointer-affordance) y la utilidad '.cursor-pointer'; nada viene del preflight. El fix cursor-pointer/disabled:cursor-not-allowed queda intacto (sin cambio de comportamiento); dotnet build verde (0 errores); no existe ButtonTest dedicado, suite Web no aplicable a un comment. Acceptance ticked en el md del item.

### 2026-09-19 @Arggon
Review verdict (coordinator): APPROVED. PR #459 — atribución corregida con verificación primaria (preflight.css de tailwindcss@4.3.3 sin reglas cursor para button; la regla global button:not(:disabled){cursor:pointer} del proyecto es propia, no preflight); estilo del archivo y nota de cascade disabled preservados. Hallazgo del agente registrado: el cursor-pointer de Button.razor es hoy redundante vs la regla global de Styles/app.css — queda como defensa en profundidad deliberada, sin follow-up. Mergeado en dev.
