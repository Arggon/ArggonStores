---
type: task
status: todo
id: task-issue-40
title: "issue #40: API: no devolver ex.Message a clientes anónimos en BadRequest"
parent: story-imported-issues
labels: [security]
created: "2026-09-16"
updated: "2026-09-16"
issue: 40
---
Follow-up from the #287 code review (seguridad, LOW, preexistente).

`StorefrontController.CreatePaymentPreference` (y paths anónimos similares) devuelve `BadRequest(ex.Message)` con mensajes de excepciones internas (`DomainValidationException`, `InvalidOperationException`) a clientes no autenticados.

**Proposal:** mapear a mensajes genéricos aptos para el cliente y loguear el detalle server-side.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #40

### 2026-09-16 @Arggon
Verdict (code review, lead architect): **APPROVED**. Sanitización correcta en los paths anónimos (DeleteCart, CreateOrder, CreatePaymentPreference ×2 vía filtered catch), logging server-side preservado, mensajes fijos como constantes. El inventario de sitios keep-as-contract es razonable (X-Order-Token, unknown-store semantics, Register con DomainValidationException curados). 4 tests de integración nuevos (fixture Postgres real, asserts de ausencia de leak) + suite completa 965/965. Follow-up recomendado aceptado: fileo task para endurecer Register. Merge del PR #86.
