---
type: task
status: in_progress
id: task-issue-18
title: "issue #18: UI: endurecer attribute splatting en Input, LoadingSpinner y QuantityStepper (mismo patrón que #299)"
assignee: Arggon
branch: feat/task-issue-18
parent: story-imported-issues
labels: [blazor, priority-medium, security, ui]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T21:17:25.366Z"
issue: 18
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-18
---
### Problema
El endurecimiento de #299 (PR #406) dejó a los otros 3 componentes UI con splat crudo y sin filtro:
- `Components/UI/Input.razor` — 2 splats (`<input>`/`<textarea>`), `CaptureUnmatchedValues` sin denylist. Es el de mayor riesgo: un `onchange`/`oninput` splatteado por un caller pisaría el binding interno.
- `Components/UI/LoadingSpinner.razor` — splat sin filtro.
- `Components/UI/QuantityStepper.razor` — splat sin filtro.

Hoy ningún caller pasa strings `on*` y el único delegado que pasa es legítimo (`CheckoutPaymentModal.razor:121` pasa `onkeydown` como `EventCallback` a `Input`), pero la superficie queda abierta al mismo vector que cerró #299.

### Tareas
- [ ] Extraer helper compartido de filtrado/detección (DRY sobre las 4 implementaciones; permite testear el path de release una sola vez).
- [ ] Aplicar denylist `on*` (case-insensitive) + throw en DEBUG / log warning en release, igual que `Button.razor`.
- [ ] Migrar `CheckoutPaymentModal` del `onkeydown` splatteado a un parámetro declarado en `Input` (ej. `OnKeyDown`), como se hizo con `OnClick` en #299.
- [ ] Alinear casing de `class` (exclusión y merge) con `OrdinalIgnoreCase` (mismo fix que recibió Button).
- [ ] Cobertura del path de release: `FakeLogger` (`Microsoft.Extensions.Diagnostics.Testing`) y/o proyecto/pata de tests en Release — gap aceptado y documentado en el design de #299.
- [ ] Documentar el contrato del splat (XML docs) en los 3 componentes.

Detectado durante el security review de PR #294 y la implementación de #299. Severidad: minor/endurecimiento.

Referencias: #299, PR #406 (incluye design con decisiones y trade-offs reutilizables).

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #18

### 2026-09-16 @Arggon
Evidencia de la ola W10 del refactor de specs (PR #98, task-refactor-specs-w10-blazor-ui): `spec-ui-attribute-splat-hardening-131` quedó scoped a los componentes realmente endurecidos (`Button`, `PagerNav`, con throw en DEBUG / warn+drop en release). `Input.razor`, `LoadingSpinner.razor` y `QuantityStepper.razor` siguen splatteando `AdditionalAttributes` sin filtro — exactamente el scope de este issue; la spec documenta el gap.
