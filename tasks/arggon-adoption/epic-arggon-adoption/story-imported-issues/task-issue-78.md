---
type: task
status: in_progress
id: task-issue-78
title: "issue #78: Tests bUnit: base común para el setup de mocks de Storefront"
assignee: Arggon
parent: story-imported-issues
labels: []
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T07:44:50.694Z"
issue: 78
---
### Contexto
Follow-up del code review de #269 (PR #312). Los tests de Storefront duplican ~50 líneas de setup de mocks casi 1:1 (`StorefrontCheckoutFocusTest`, `StorefrontCartAddFeedbackTest`, `StorefrontCustomerSessionTest`, etc.).

### Propuesta
Extraer `StorefrontTestBase` (o factory) con el registro de servicios/mocks común, y migrar los tests existentes. No bloquea ningún PR actual.

Labels: refactor, blazor, tests

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #78
