---
type: bug
status: todo
id: bug-issue-58
title: "issue #58: Guest cart: error 400 en POST /api/storefront/carts y 404 posterior al eliminar ('No se pudo guardar el carrito')"
parent: story-imported-issues
labels: [bug, api]
created: "2026-09-16"
updated: "2026-09-16"
issue: 58
---
### Problema
Detectado en el smoke manual de #278. Checkout de invitado en la tienda principal muestra "No se pudo guardar el carrito": `400` en `POST /api/storefront/carts?subdomain=principal` (persistencia de carrito invitado) y un `404` posterior al eliminar el carrito. El checkout igualmente se completa, pero la persistencia/limpieza del carrito invitado falla.

### Solución propuesta
- Diagnosticar la validación que rechaza el POST (payload, subdomain, anonymous id) y el 404 en delete (carrito ya eliminado / id inexistente).
- Corregir y silenciar el toast si la falla es esperada/benigna.

### Verificación
- Test de integración del endpoint + smoke manual de checkout invitado.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #58
