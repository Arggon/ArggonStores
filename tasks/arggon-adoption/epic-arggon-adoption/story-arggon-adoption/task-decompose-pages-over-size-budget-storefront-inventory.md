---
type: task
status: in_progress
id: task-decompose-pages-over-size-budget-storefront-inventory
title: "Decompose pages over size budget (Storefront, Inventory)"
assignee: Arggon
branch: feat/task-decompose-pages-over-size-budget-storefront-inventory
parent: story-arggon-adoption
labels: [architectural-debt]
created: "2026-09-16"
updated: "2026-09-19"
claimed_at: "2026-09-19T18:03:02.743Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-decompose-pages-over-size-budget-storefront-inventory
---

<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-decompose-pages-over-size-budget-storefront-inventory.md
  Leaves live only under a story. id is the filename stem: task-decompose-pages-over-size-budget-storefront-inventory.
  CLI `arggon create task decompose-pages-over-size-budget-storefront-inventory` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Decompose pages over size budget (Storefront, Inventory)

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] `StorefrontCatalog` exists (`Components/Storefront/StorefrontCatalog.razor` + `.razor.cs`) and owns the catalog plane per spec-inventory-component-decomposition-056: hero + search, category chips, product grid, pagination, weight modal, cart aside + checkout form, toast host.
- [x] `Storefront.razor` is the orchestrator: it renders `StorefrontOrderConfirmation` when an order confirmation or payment return is active and selects the catalog view otherwise (via the catalog's `CatalogActive` gate — the component stays mounted so payment-return deep links still boot the catalog exactly once and "Crear Otro Pedido" re-reveals it with retained state; behavior pinned by the Storefront*Test suite).
- [x] Behavior preserved: no route/markup/flow changes; full `tests/ArggonStores.Web.Tests` suite green (1410/1410, three runs); search debounce, subdomain reload (task-issue-7), staleness guards, payment-return processing and order-token hygiene moved verbatim along their component boundaries.
- [x] Duplicated 500 ms keystroke-debounce machinery (Storefront catalog + Inventory) extracted once into `Helpers/SearchDebounceScheduler.cs`; `SearchDebounceTaskForTests` seams unchanged for Inventory, migrated mechanically to the catalog instance for Storefront.
- [x] Real-browser smoke (Playwright, E2E suite from this worktree): storefront catalog + search + cart drawer, pagination history (back/forward, deep-link clamp), checkout reveal + form accessibility, inventory grid + "Total de Productos" KPI — desktop and 390x844 mobile.
- [x] Line-budget inventory before → after recorded via `arggon comment` (see item comments).
- [ ] Budgets fully met — PARTIALLY MET, residual documented (spec 056 "Update" note, ADR-0001 rule 3): orchestrator 344 combined lines vs the 150-line scenario (payment-return / orphan-orderId / token-envelope / host-validation contracts merged after the estimate); `Inventory.razor.cs` 475 vs 300 (file is only orchestration per the spec's own definition; further reduction needs an unnamed data-plane extraction). Follow-up recommended.

## Notes

### 2026-09-16 @Arggon
Origen: ola W09 (task-refactor-specs-w09-inventory-dashboard, PR #97). Presupuesto de descomposición (`spec-inventory-component-decomposition-056`, cap 300 líneas) violado: `Storefront.razor.cs` 719 líneas (+186 razor), `Inventory.razor.cs` 413; no existe el componente `StorefrontCatalog` que la spec describe. Extraer subcomponentes/catálogo según la spec.
