---
type: task
status: done
id: task-issue-15
title: "issue #15: Tests: smoke de lector de pantalla (NVDA) del anuncio único del toast de carrito"
assignee: Arggon
parent: story-imported-issues
labels: [enhancement, blazor]
created: "2026-09-16"
updated: "2026-09-17"
issue: 15
---
### Contexto

Item de verificación pendiente del issue #300 y del change archivado `2026-09-14-update-toast-a11y-and-cleanup` (design.md, Open Questions): el fix de doble anunciación se validó con bUnit + snapshot de accesibilidad de Playwright, pero el anuncio real depende del par SR/navegador.

### Qué validar

En Windows con NVDA + Chrome/Firefox, sobre `/marketplace/stores/principal`:

1. Agregar un producto unitario y uno por peso (modal de cantidad).
2. Confirmar que el mensaje "Producto agregado al carrito" se anuncia **una sola vez** (polite) — antes del fix se anunciaba dos veces (assertive + polite).
3. Confirmar que se escucha el anuncio de estado del carrito ("Carrito: N artículos.") sin duplicar el texto del toast.
4. Confirmar que tras el auto-dismiss no queda anuncio residual.

### Evidencia esperada

Notar en el issue los resultados por combinación NVDA/Chrome y NVDA/Firefox; cualquier duplicación reproducible se reabre como bug con la grabación.

### Verificación

- Sin automatización posible (NVDA no corre en el entorno Linux de CI); es smoke manual.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #15

### 2026-09-17 @Arggon
DECISION (producto, via coordinator): opcion (b) - el mecanismo queda verificado por cobertura automatizada (axe + tests de announcement de #169/#192); la verificacion con NVDA real se mueve a la checklist de release manual (los 4 puntos de validacion de este item son la checklist). Cerrar como decision, no como verificacion ejecutada.

### 2026-09-18 @Arggon
Materializada la checklist de release manual que la decisión del 2026-09-17 referenciaba (docs/runbooks/release-checklist.md, indexada en el README de runbooks): los 4 puntos de validación NVDA de este ítem son su primera sección. Issue GH #411 cerrado.
