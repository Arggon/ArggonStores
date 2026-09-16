---
type: bug
status: in_progress
id: bug-issue-83
title: "issue #83: Web: escapar valores en QueryKeys para evitar colisiones de cache key"
assignee: Arggon
branch: fix/bug-issue-83
parent: story-imported-issues
labels: [bug, blazor]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T22:46:49.284Z"
issue: 83
worktree_path: /home/arggon/Projects/ArggonStores-am-bug-issue-83
---
Follow-up de #268 (PR #307), hallazgo de code review.

`QueryKeys.StorefrontProducts` (`src/blazor/ArggonStores.Web/Services/QueryKeys.cs:88-89`) interpola `subdomain` y `search` sin escapar, usando `:` como separador. Un término de búsqueda que contenga `:` puede colisionar con la forma estructurada de otra clave.

Impacto real: bajo — cache client-side de catálogo público; peor caso es mostrar una página cacheada incorrecta dentro de la sesión hasta expirar (staleTime 2 min / absoluto 15 min).

Propuesta: reusar el patrón de `SerializeParams` (`Uri.EscapeDataString`, líneas 100-107) o un delimitador que no aparezca en texto libre, para `StorefrontProducts` y revisar `MarketplaceSearch` que comparte el patrón.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #83
