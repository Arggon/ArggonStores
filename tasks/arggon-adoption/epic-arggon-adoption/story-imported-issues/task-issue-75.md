---
type: task
status: in_progress
id: task-issue-75
title: "issue #75: API: validar configuración de PosSettings.CurrencySymbol/CurrencyCode en binding"
assignee: Arggon
branch: feat/task-issue-75
parent: story-imported-issues
labels: [enhancement, api]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T02:21:41.284Z"
issue: 75
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-75
---
## Follow-up de #272 (code review de seguridad, hallazgo Low)

`PublicStoreDto` ahora expone `PosSettings.CurrencySymbol`/`CurrencyCode` vía `GET /api/public/stores/{subdomain}` y el storefront los renderiza en cada precio. El valor proviene de configuración de servidor (trust boundary correcta), pero se emite y propaga **sin validación** de longitud, contenido ni normalización:

- `PosSettings` (`src/api/ArggonStores.Domain/Configuration/PosSettings.cs:10-11`) no valida en binding
- Un símbolo vacío ya se maneja con fallback `"$"` en el cliente (`Formatting.DefaultCurrencySymbol`), pero un valor largo o con caracteres de control viajaría íntegro al payload público y a todo el render del storefront

## Propuesta

1. Validación en binding de `PosSettings` (p. ej. `IOptions` validation / `ValidateDataAnnotations`): `CurrencySymbol` y `CurrencyCode` no vacíos tras trim, longitud máxima acotada (p. ej. 8 chars para símbolo, 3 para código ISO), sin caracteres de control.
2. Considerar trim del valor al mapear en `PublicController`.

## No cubierto por otros issues

- Rate limiting de endpoints públicos anónimos: ya trackeado en #305 (se extendió con comentario para incluir `PublicController`).

## Contexto

- Fuente del hallazgo: code review de seguridad del cambio `2026-09-07-add-storefront-currency-symbol-from-publicstore`
- El render Blazor es XSS-safe (interpolación con encoding automático, sin `MarkupString`), por lo que esto es hardening, no vulnerabilidad.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #75
