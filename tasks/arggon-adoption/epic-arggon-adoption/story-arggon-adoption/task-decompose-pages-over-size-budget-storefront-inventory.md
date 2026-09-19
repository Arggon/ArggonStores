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

### 2026-09-19 @Arggon
Extraction complete on feat/task-decompose-pages-over-size-budget-storefront-inventory (PR follows). Line inventory before -> after (wc -l):

- Pages/Storefront.razor: 189 -> 34
- Pages/Storefront.razor.cs: 1009 -> 310
- Pages/Storefront combined: 1198 -> 344 (spec-056 scenario: <150; residual documented, see below)
- NEW Components/Storefront/StorefrontCatalog.razor: 176
- NEW Components/Storefront/StorefrontCatalog.razor.cs: 807 (spec-named component; the catalog plane moved verbatim)
- NEW Helpers/SearchDebounceScheduler.cs: 82 (dedupes the 500 ms keystroke debounce that existed verbatim in Storefront and Inventory)
- Pages/Inventory.razor: 150 -> 150 (markup already <200)
- Pages/Inventory.razor.cs: 494 -> 475 (spec-056 scenario: <300; residual documented, see below)

Boundary decisions vs spec: (1) StorefrontCatalog stays MOUNTED on the page and its view is gated by a CatalogActive parameter instead of an if/else, because the observable contract requires the catalog boot to run exactly once in the background on payment-return deep links (StorefrontPaymentReturnTest pins GetStorefrontProductsAsync Times.Once with ?page=2) and "Crear Otro Pedido" must re-reveal the catalog instantly with retained state. (2) Subdomain-change reload (task-issue-7) split along the same boundary: the catalog reloads its plane via its own OnParametersSetAsync guard; the page resets the order-flow state. (3) The payment-return / orphan-orderId / order-token-envelope / init_point host-validation cluster stays on the orchestrator; HandleOrderCreated stays on the page (StorefrontOrderTokenSweepTest reflects it). (4) Inventory modals per spec-056 were already extracted in earlier work; the only spec-faithful reduction left for Inventory.razor.cs was the debounce dedupe - the file now contains only orchestration per the spec's own definition, so reaching <300 would need an unnamed data-plane extraction; recommend a follow-up item instead of forcing one here.

Gates: tests/ArggonStores.Web.Tests 1410/1410 green (three runs; one transient StorefrontCartStateTest stall under load, healed in isolation - known bug-webtests-parallel-stall-under-load). E2E Playwright from this worktree: full tests/ArggonStores.E2E.Tests 15/15, including a temporary smoke matrix (run twice, file removed from the PR): storefront catalog + search round-trip + cart drawer, pagination history (back/forward, deep-link clamp), checkout reveal + form accessibility on desktop; inventory grid + "Total de Productos" KPI on desktop and 390x844 mobile; storefront cart round-trip on mobile. Smoke reproduction for review: dotnet test tests/ArggonStores.E2E.Tests --filter Category=E2E.

Also verified pre-existing spec-056 items already green on this branch: CashShift DTOs consolidated in Shared, Models dead code removed, PendingOrdersSidebar partial split. spec-056 "Update" note and the task acceptance checklist record all of this.

### 2026-09-19 @Arggon
Review verdict (coordinator): APPROVED. PR #475 — boundary decisions bien argumentadas contra el contrato observable (CatalogActive gated view preserva el Times.Once del payment-return y el reveal instantaneo de 'Crear Otro Pedido'; reload por subdominio dividido por el mismo borde con guards verbatim; cluster payment-return en el orquestador); SearchDebounceScheduler deduplica el debounce verbatim; Inventory fiel a la spec (modales ya extraidos). Gates: suite 1410/1410 x3 + E2E 15/15 + smoke propio del coordinator (24 cards, paginacion URL-sync, reveal form 139px enfocado). Residuales documentados y fileados como task-split-storefront-catalog-data-plane (catalog 807 + presupuestos de pagina). Mergeado en dev.
