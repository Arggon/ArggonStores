---
type: task
status: todo
id: task-issue-57
title: "issue #57: Storefront: no existe página UI de registro de clientes (/account/register da 404)"
parent: story-imported-issues
labels: [enhancement, blazor, ux]
created: "2026-09-16"
updated: "2026-09-16"
issue: 57
---
### Problema
Detectado en el smoke manual de #278. La API expone `POST /api/account/register` (se registró un cliente shopper@test.com vía API), pero no existe página UI de registro: `/account/register` devuelve 404. Los compradores no pueden crear cuenta de cliente desde la tienda.

### Solución propuesta
- Crear página de registro de cliente en Blazor (nombre, email, password) consumiendo el endpoint existente, con estilo Cart Arc (DESIGN.md) y redirección post-registro.

### Verificación
- bUnit de la página + smoke manual de registro end-to-end.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #57
