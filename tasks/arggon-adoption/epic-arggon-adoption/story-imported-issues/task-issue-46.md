---
type: task
status: in_progress
id: task-issue-46
title: "issue #46: API: acotar cantidad superior de líneas de carrito (hoy solo limita el stock)"
assignee: Arggon
branch: feat/task-issue-46
parent: story-imported-issues
labels: [enhancement]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T00:19:04.849Z"
issue: 46
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-46
---
### Problema
La única cota superior para `Quantity` en `CartService.UpsertCartAsync` (src/api/ArggonStores.Application/Cart/CartService.cs ~líneas 115-135) es el stock disponible. Un stock mal configurado permitiría cantidades absurdas (p. ej. 999999999999.99) que pasan la validación de decimales.

### Contexto
Hallazgo BAJO (preexistente) del code review de seguridad del PR #360 (issue #285). La integridad de cálculos no está comprometida (Money.Round + stock check previo), pero un límite explícito haría el contrato más defendible.

### Sugerencia
Rechazar `Quantity` sobre un máximo explícito (p. ej. 10_000) con mensaje de validación, o definir el límite por tipo de unidad (peso vs unidad).

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #46
