---
type: task
status: in_progress
id: task-issue-77
title: "issue #77: Storefront: breakdown de IVA por tasa en el resumen del carrito (IVA 13%: $X / IVA 21%: $Y)"
assignee: Arggon
branch: feat/task-issue-77
parent: story-imported-issues
labels: [enhancement, blazor]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T02:21:41.309Z"
issue: 77
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-77
---
### Contexto
Con #271 el resumen del carrito pasó a una etiqueta genérica "IVA" (monto correcto vía `GetTaxTotal()`), porque los productos pueden tener tasas distintas y la tasa efectiva no tiene significado legal. Quedó como enhancement futuro mostrar el desglose por tasa.

### Propuesta
Agrupar las líneas del carrito por `TaxRate` y renderizar una fila por tasa cuando haya más de una (ej. `IVA 13%: $1.30`, `IVA 21%: $2.10`); con una sola tasa mantener la fila simple actual. La suma debe seguir siendo exactamente `GetTaxTotal()`.

### Referencias
- BigCommerce: "Show each tax rate individually" como alternativa al summarized line item — https://support.bigcommerce.com/s/article/Tax-Overview
- Análisis completo en el comentario de #271.

### Verificación
- bUnit: carrito con tasas mixtas muestra una fila por tasa cuya suma es GetTaxTotal(); carrito con tasa única muestra una sola fila.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #77
