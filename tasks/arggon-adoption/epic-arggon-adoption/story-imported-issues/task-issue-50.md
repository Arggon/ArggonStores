---
type: task
status: todo
id: task-issue-50
title: "issue #50: Storefront cart: mostrar el detalle de validación del servidor en errores de sync (p.ej. 'multiples of 0.5 only')"
parent: story-imported-issues
labels: [blazor]
created: "2026-09-16"
updated: "2026-09-16"
issue: 50
---
### Problema
Descubierto en el smoke test de #282: al enviar un peso inválido (0.3 kg), el servidor responde 400 con `"Invalid quantity for {product}: multiples of 0.5 only."`, pero la UI del storefront muestra solo un banner genérico "No se pudo guardar el carrito. Vuelve a intentarlo.". El usuario no sabe por qué falló ni cuál es el paso válido.

### Solución propuesta
- Surfacear el mensaje de validación del servidor (o una versión localizada/amigable del mismo) en el feedback de error de sincronización del carrito.
- Considerar validación previa client-side usando `CartItem.QuantityStepFor` antes del POST.

### Verificación
- Test bUnit: sync fallida con error de validación muestra el detalle, no solo el banner genérico.
- Smoke Playwright: ingresar 0.3 kg y ver el mensaje de paso de 0.5.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #50
