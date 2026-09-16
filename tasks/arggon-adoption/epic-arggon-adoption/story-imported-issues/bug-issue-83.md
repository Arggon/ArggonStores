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

### Acceptance

- [x] `QueryKeys.StorefrontProducts` escapes `subdomain` and `search` with `Uri.EscapeDataString` — a `search` containing `:` can no longer collide with the structured form of another key.
- [x] Same-pattern free-text builders reviewed and fixed: `MarketplaceSearch` (query), `StoreBySubdomain`, `PublicStore`, `StorefrontCategories`, `StorefrontProduct` (subdomain), `ProductByBarcode` (barcode). New private `Esc` helper mirrors `SerializeParams`.
- [x] Keys remain stable for sane inputs: `EscapeDataString` leaves unreserved characters (letters, digits, `-`, `_`, `.`, `~`) unchanged, so typical subdomains/searches produce byte-identical keys; inputs with reserved chars change key shape (acceptable — ephemeral client-side cache, 2–15 min).
- [x] Unit tests added (`QueryKeysFreeTextEscapingTests`, 14 cases): colon-bearing search/subdomain cannot produce a key equal to a structurally-different key; empty/unicode/`:`-cluster inputs produce stable keys; sanity assertions on legacy plain-key shapes.
- [x] `dotnet build` at root: 0 errors. `dotnet test tests/ArggonStores.Web.Tests`: 902/902 pass (one unrelated timing-flaky `Orders_HardLoad_SessionRestoresLate` run passed on retry and in isolation).
- [x] `QueryCacheService` untouched.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #83


### 2026-09-16 @Arggon
Review verdict (coordinator): APPROVED. PR #120: helper Esc (Uri.EscapeDataString, patrón SerializeParams existente) en StorefrontProducts + MarketplaceSearch + 4 siblings con el mismo defecto (StoreBySubdomain, PublicStore, StorefrontCategories, StorefrontProduct, ProductByBarcode). Estabilidad de keys para inputs sane (unreserved chars intactos). 14 casos de test anti-colisión. 902/902.
